using System.Security.Cryptography;
using System.Text.Json;
using LLMChat.Api.Models;
using Microsoft.AspNetCore.DataProtection;

namespace LLMChat.Api.Services;

public sealed class ClaimDatasetService(ClaimPredictionBaseline baseline, IConfiguration configuration,
    IHostEnvironment environment, IDataProtectionProvider protectionProvider, ILogger<ClaimDatasetService> logger)
{
    private const int SchemaVersion = 1;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly IDataProtector protector = protectionProvider.CreateProtector("LLMChat.Api.ClaimDataset.v1");
    private readonly SemaphoreSlim extractionLock = new(1, 1);
    private string DatasetDirectory => configuration["ClaimPrediction:DatasetDirectory"]
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "McpLearning", "ClaimPrediction", "Datasets");

    public async Task<ClaimBatchSummary> ExtractAsync(ClaimBatchRequest request, CancellationToken cancellationToken)
    {
        if (!request.InvoiceDateFrom.HasValue || !request.InvoiceDateTo.HasValue)
            throw new ArgumentException("Both invoiceDateFrom and invoiceDateTo are required.");
        DateOnly from = request.InvoiceDateFrom.Value;
        DateOnly to = request.InvoiceDateTo.Value;
        if (to < from || to.DayNumber - from.DayNumber > 6 || to == DateOnly.MaxValue)
            throw new ArgumentException("Invoice dates must be ordered and cover at most seven inclusive days.");
        await extractionLock.WaitAsync(cancellationToken);
        try
        {
            string queryHash = await QueryHashAsync(cancellationToken);
            var rows = await baseline.ReadRowsAsync(cancellationToken, from, to);
            if (queryHash != await QueryHashAsync(cancellationToken))
                throw new InvalidOperationException("The query changed during extraction; no batch was saved.");
            if (rows.Count == 0) throw new InvalidOperationException("The query returned no claims; no batch was saved.");
            var reduced = rows.Select(row => row with { PreAuthNo = string.IsNullOrWhiteSpace(row.PreAuthNo) ? null : "present" }).ToArray();
            var summary = new ClaimBatchSummary(Guid.NewGuid(), from, to, DateTimeOffset.UtcNow, reduced.Length,
                reduced.Count(row => !row.Rejected), reduced.Count(row => row.Rejected), queryHash);
            var batch = new DatasetBatch(SchemaVersion, summary, reduced);
            byte[] plaintext = JsonSerializer.SerializeToUtf8Bytes(batch, JsonOptions);
            byte[] encrypted;
            try { encrypted = protector.Protect(plaintext); }
            finally { CryptographicOperations.ZeroMemory(plaintext); }
            Directory.CreateDirectory(DatasetDirectory);
            string path = Path.Combine(DatasetDirectory, $"{summary.BatchId:D}.batch");
            string temporary = Path.Combine(DatasetDirectory, $"{summary.BatchId:D}.tmp");
            try
            {
                await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, true))
                    await stream.WriteAsync(encrypted, cancellationToken);
                File.Move(temporary, path);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
            logger.LogInformation("Saved protected claim batch {BatchId} ({From} to {To}, {Count} claims).", summary.BatchId, from, to, rows.Count);
            return summary;
        }
        finally { extractionLock.Release(); }
    }

    public async Task<ClaimDatasetEvaluationResponse> EvaluateAsync(ClaimDatasetEvaluationRequest request, CancellationToken cancellationToken)
    {
        if (request.TrainingBatchIds is null || request.HoldoutBatchIds is null
            || request.TrainingBatchIds.Length == 0 || request.HoldoutBatchIds.Length == 0
            || request.TrainingBatchIds.Length + request.HoldoutBatchIds.Length > 100)
            throw new ArgumentException("Provide 1 to 100 total training and holdout batch IDs, with at least one in each group.");
        var allIds = request.TrainingBatchIds.Concat(request.HoldoutBatchIds).ToArray();
        if (allIds.Any(id => id == Guid.Empty) || allIds.Distinct().Count() != allIds.Length)
            throw new ArgumentException("Batch IDs must be nonempty and distinct across both groups.");
        if (request.Cutoff == default || request.Cutoff.Kind != DateTimeKind.Unspecified)
            throw new ArgumentException("Cutoff must be a database-local date/time without a timezone offset.");

        var batches = new List<DatasetBatch>();
        foreach (var id in allIds) batches.Add(await LoadAsync(id, cancellationToken));
        if (batches.Select(batch => batch.Summary.QuerySha256).Distinct(StringComparer.Ordinal).Count() != 1)
            throw new InvalidOperationException("Batches use different query versions; extract consistent batches before evaluating.");
        var ordered = batches.OrderBy(batch => batch.Summary.InvoiceDateFrom).ToArray();
        for (int i = 1; i < ordered.Length; i++)
            if (ordered[i].Summary.InvoiceDateFrom <= ordered[i - 1].Summary.InvoiceDateTo)
                throw new InvalidOperationException("Batch invoice date ranges overlap; use non-overlapping batches.");
        var trainBatches = batches.Take(request.TrainingBatchIds.Length).ToArray();
        var holdoutBatches = batches.Skip(request.TrainingBatchIds.Length).ToArray();
        var trainRows = trainBatches.SelectMany(batch => batch.Rows).ToArray();
        var testRows = holdoutBatches.SelectMany(batch => batch.Rows).ToArray();
        if (trainRows.Concat(testRows).Select(row => row.ClaimId).Distinct(StringComparer.Ordinal).Count() != trainRows.Length + testRows.Length)
            throw new InvalidOperationException("Duplicate claims occur across batches; evaluation cannot proceed.");
        var train = trainRows.Where(row => row.SubmittedOn.HasValue && row.ResponseReceivedOn.HasValue
            && row.ResponseReceivedOn >= row.SubmittedOn && row.SubmittedOn < request.Cutoff
            && row.ResponseReceivedOn < request.Cutoff).ToArray();
        var test = testRows.Where(row => row.SubmittedOn.HasValue && row.ResponseReceivedOn.HasValue
            && row.ResponseReceivedOn >= row.SubmittedOn && row.SubmittedOn >= request.Cutoff).ToArray();
        if (train.Length < 30 || test.Length < 30 || !train.Any(row => row.Rejected) || !train.Any(row => !row.Rejected)
            || !test.Any(row => row.Rejected) || !test.Any(row => !row.Rejected))
            throw new InvalidOperationException($"Insufficient eligible data: training={train.Length}, holdout={test.Length}; each requires at least 30 claims and both outcomes. Training responses must precede the cutoff.");
        bool majority = train.Count(row => row.Rejected) >= train.Length / 2.0;
        var comparisons = new Dictionary<string, ClaimExperimentMetrics>(StringComparer.Ordinal);
        foreach (string algorithm in new[] { "logistic", "fastTree" })
        {
            var model = ClaimMlModel.Train(train, algorithm, cancellationToken);
            var scores = ClaimMlModel.Predict(model.Context, model.Model, test);
            comparisons.Add(algorithm, ClaimPredictionExperiment.Evaluate(test.Select((row, i) =>
                (row.Rejected, scores[i], majority, row.PayerId)).ToArray()));
        }
        return new ClaimDatasetEvaluationResponse(request.Cutoff, trainBatches.Select(batch => batch.Summary).ToArray(),
            holdoutBatches.Select(batch => batch.Summary).ToArray(), train.Length, test.Length,
            trainRows.Length - train.Length, testRows.Length - test.Length, comparisons,
            "Final-state data can leak post-submission changes; response timestamps may not identify final outcomes. This comparison is exploratory and does not validate production predictions. Repeated evaluation on the same holdout makes it unsuitable as a final untouched test.");
    }

    private async Task<DatasetBatch> LoadAsync(Guid id, CancellationToken cancellationToken)
    {
        string path = Path.Combine(DatasetDirectory, $"{id:D}.batch");
        if (!File.Exists(path)) throw new InvalidOperationException($"Batch {id:D} was not found.");
        byte[] ciphertext = await File.ReadAllBytesAsync(path, cancellationToken);
        byte[] plaintext = protector.Unprotect(ciphertext);
        try
        {
            var batch = JsonSerializer.Deserialize<DatasetBatch>(plaintext, JsonOptions)
                ?? throw new InvalidDataException("The dataset batch is empty.");
            if (batch.SchemaVersion != SchemaVersion || batch.Summary.BatchId != id || batch.Rows is null
                || batch.Summary.Claims != batch.Rows.Length)
                throw new InvalidDataException("The dataset batch is incompatible or invalid.");
            return batch;
        }
        finally { CryptographicOperations.ZeroMemory(plaintext); }
    }

    private async Task<string> QueryHashAsync(CancellationToken cancellationToken)
    {
        string path = Path.Combine(environment.ContentRootPath, "ClaimPrediction", "claim-baseline.sql");
        await using var stream = File.OpenRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken));
    }

    private sealed record DatasetBatch(int SchemaVersion, ClaimBatchSummary Summary, ClaimPredictionBaseline.ClaimFeatures[] Rows);
}
