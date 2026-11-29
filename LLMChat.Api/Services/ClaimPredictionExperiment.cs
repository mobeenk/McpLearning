using System.Text.Json;
using LLMChat.Api.Models;
using Microsoft.ML;

namespace LLMChat.Api.Services;

public sealed class ClaimPredictionExperiment(ClaimPredictionBaseline baseline, IConfiguration configuration, ILogger<ClaimPredictionExperiment> logger)
{
    private const int SchemaVersion = 2;
    private const string Warning = "Experimental final-state data; score is uncalibrated and not a validated pre-submission probability. Do not use for clinical, coverage, or billing decisions.";
    private readonly SemaphoreSlim trainingLock = new(1, 1);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private string ModelDirectory => configuration["ClaimPrediction:ModelDirectory"]
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "McpLearning", "ClaimPrediction");

    public async Task<ClaimExperimentTrainingResponse> TrainAsync(ClaimExperimentTrainingRequest request, CancellationToken cancellationToken)
    {
        if (request.Algorithm is not ("logistic" or "fastTree"))
            throw new ArgumentException("Algorithm must be logistic or fastTree.");
        if (request.AllowRandomValidation == request.Cutoff.HasValue)
            throw new ArgumentException("Provide either cutoff or allowRandomValidation=true, not both.");
        if (request.Cutoff.HasValue && (request.Cutoff.Value == default || request.Cutoff.Value.Kind != DateTimeKind.Unspecified))
            throw new ArgumentException("Cutoff must be a database-local date/time without a timezone offset.");
        if (request.InvoiceDateFrom.HasValue != request.InvoiceDateTo.HasValue)
            throw new ArgumentException("Provide both invoiceDateFrom and invoiceDateTo, or omit both.");
        DateOnly from = request.InvoiceDateFrom ?? new DateOnly(2026, 10, 29);
        DateOnly to = request.InvoiceDateTo ?? new DateOnly(2026, 10, 29);
        await trainingLock.WaitAsync(cancellationToken);
        try
        {
            var rows = await baseline.ReadRowsAsync(cancellationToken, from, to);
            var valid = rows.Where(row => row.SubmittedOn.HasValue && row.ResponseReceivedOn.HasValue
                && row.ResponseReceivedOn >= row.SubmittedOn).ToArray();
            ClaimPredictionBaseline.ClaimFeatures[] train;
            var comparisons = new Dictionary<string, ClaimExperimentMetrics>(StringComparer.Ordinal);
            string[] algorithms = ["logistic", "fastTree"];
            int excluded;
            string mode;
            if (request.AllowRandomValidation)
            {
                train = valid;
                if (train.Length < 100 || !train.Any(row => row.Rejected) || !train.Any(row => !row.Rejected))
                    throw new InvalidOperationException("Random validation requires at least 100 valid claims and both outcomes.");
                foreach (string algorithm in algorithms)
                {
                    var predictions = new List<(bool Actual, double Probability, bool Baseline, int? PayerId)>();
                    for (uint fold = 0; fold < 5; fold++)
                    {
                        var foldTrain = train.Where(row => ClaimPredictionBaseline.FNV1a(row.ClaimId) % 5 != fold).ToArray();
                        var foldTest = train.Where(row => ClaimPredictionBaseline.FNV1a(row.ClaimId) % 5 == fold).ToArray();
                        if (foldTest.Length == 0 || !foldTrain.Any(row => row.Rejected) || !foldTrain.Any(row => !row.Rejected))
                            throw new InvalidOperationException("The random validation folds do not contain enough claims or outcomes.");
                        var foldModel = ClaimMlModel.Train(foldTrain, algorithm, cancellationToken);
                        var scores = ClaimMlModel.Predict(foldModel.Context, foldModel.Model, foldTest);
                        bool majority = foldTrain.Count(row => row.Rejected) >= foldTrain.Length / 2.0;
                        for (int i = 0; i < foldTest.Length; i++)
                            predictions.Add((foldTest[i].Rejected, scores[i], majority, foldTest[i].PayerId));
                    }
                    comparisons.Add(algorithm, Evaluate(predictions.ToArray()));
                }
                excluded = rows.Count - train.Length;
                mode = "random-five-fold";
            }
            else
            {
                DateTime cutoff = request.Cutoff!.Value;
                train = valid.Where(row => row.SubmittedOn < cutoff && row.ResponseReceivedOn < cutoff).ToArray();
                var test = valid.Where(row => row.SubmittedOn >= cutoff).ToArray();
                if (train.Length < 30 || test.Length < 30 || !train.Any(row => row.Rejected) || !train.Any(row => !row.Rejected)
                    || !test.Any(row => row.Rejected) || !test.Any(row => !row.Rejected))
                    throw new InvalidOperationException("The cutoff must produce at least 30 training and 30 evaluation claims, with both statuses in each set and valid response dates. Training responses must precede the cutoff.");
                bool majority = train.Count(row => row.Rejected) >= train.Length / 2.0;
                foreach (string algorithm in algorithms)
                {
                    var trained = ClaimMlModel.Train(train, algorithm, cancellationToken);
                    var scores = ClaimMlModel.Predict(trained.Context, trained.Model, test);
                    comparisons.Add(algorithm, Evaluate(test.Select((row, i) =>
                        (row.Rejected, scores[i], majority, row.PayerId)).ToArray()));
                }
                excluded = rows.Count - train.Length - test.Length;
                mode = "submission-time-holdout";
            }
            var trainedModel = ClaimMlModel.Train(train, request.Algorithm, cancellationToken);
            var response = new ClaimExperimentTrainingResponse(Guid.NewGuid(), mode, request.Cutoff, train.Length,
                train.Count(row => !row.Rejected), train.Count(row => row.Rejected), excluded,
                comparisons[request.Algorithm], Warning, from, to, request.Algorithm, comparisons);
            var known = train.SelectMany(row => ClaimPredictionBaseline.Features(row).Keys)
                .Where(key => key.Contains('=')) .Distinct(StringComparer.Ordinal).ToArray();
            var model = new ModelArtifact(SchemaVersion, response.ModelVersion, DateTimeOffset.UtcNow, response, known);
            Directory.CreateDirectory(ModelDirectory);
            string versionPath = Path.Combine(ModelDirectory, $"{model.Version:D}.json");
            string modelPath = Path.Combine(ModelDirectory, $"{model.Version:D}.zip");
            await using (var modelStream = new FileStream(modelPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                trainedModel.Context.Model.Save(trainedModel.Model, trainedModel.Schema, modelStream);
            await using (var stream = new FileStream(versionPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, true))
                await JsonSerializer.SerializeAsync(stream, model, JsonOptions, cancellationToken);
            string pointer = Path.Combine(ModelDirectory, "latest.txt");
            string temporary = Path.Combine(ModelDirectory, $"{model.Version:D}.tmp");
            try
            {
                await File.WriteAllTextAsync(temporary, model.Version.ToString("D"), cancellationToken);
                File.Move(temporary, pointer, true);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
            logger.LogInformation("Saved experimental claim model {ModelVersion} with {TrainCount} training and {TestCount} evaluation claims.", model.Version, train.Length, response.Evaluation.Count);
            return response;
        }
        finally { trainingLock.Release(); }
    }

    public async Task<ClaimExperimentPredictionResponse> PredictAsync(ClaimExperimentInput input, CancellationToken cancellationToken)
    {
        Validate(input);
        string pointer = Path.Combine(ModelDirectory, "latest.txt");
        if (!File.Exists(pointer)) throw new InvalidOperationException("No experimental model exists. Train a model first.");
        string versionText = (await File.ReadAllTextAsync(pointer, cancellationToken)).Trim();
        if (!Guid.TryParseExact(versionText, "D", out var version)) throw new InvalidDataException("Invalid model version pointer.");
        await using var stream = File.OpenRead(Path.Combine(ModelDirectory, $"{version:D}.json"));
        var model = await JsonSerializer.DeserializeAsync<ModelArtifact>(stream, JsonOptions, cancellationToken)
            ?? throw new InvalidDataException("Model artifact is empty.");
        if (model.SchemaVersion != SchemaVersion)
            throw new InvalidOperationException("The saved model uses an older format; train a new ML.NET model before prediction.");
        if (model.Version != version || model.KnownFeatures is null)
            throw new InvalidDataException("Model metadata is invalid.");
        var known = model.KnownFeatures.ToHashSet(StringComparer.Ordinal);
        var ml = new MLContext(seed: 42);
        using var modelStream = File.OpenRead(Path.Combine(ModelDirectory, $"{version:D}.zip"));
        var transformer = ml.Model.Load(modelStream, out _);
        var row = new ClaimPredictionBaseline.ClaimFeatures("", false, input.PayerId, input.PolicyId,
            input.ClinicId, input.DoctorId, input.SpecialtyId, input.ClaimType, input.Gender, input.VisitType,
            input.Age, input.Gross, input.Net, input.HasPreAuthorization == true ? "present" : null,
            input.DiagnosisCodes!, input.ServiceCodes!, null, null);
        double score = ClaimMlModel.Predict(ml, transformer, [row])[0];
        var warnings = new List<string>();
        if (input.PayerId is null || input.PolicyId is null || input.ClinicId is null || input.DoctorId is null
            || input.ClaimType is null || input.Gender is null || input.VisitType is null
            || input.Age is null || input.Gross is null || input.Net is null)
            warnings.Add("Some input fields are missing; the score may be less reliable.");
        var features = ClaimPredictionBaseline.Features(row);
        if (features.Keys.Any(key => (key.StartsWith("diagnosis=", StringComparison.Ordinal)
            || key.StartsWith("service=", StringComparison.Ordinal)) && !known.Contains(key)))
            warnings.Add("Some diagnosis or service codes were not seen during training.");
        if (features.Keys.Any(key => (key.StartsWith("payer=", StringComparison.Ordinal)
            || key.StartsWith("policy=", StringComparison.Ordinal) || key.StartsWith("clinic=", StringComparison.Ordinal)
            || key.StartsWith("doctor=", StringComparison.Ordinal)) && !known.Contains(key)))
            warnings.Add("Some payer, policy, clinic, or doctor values were not seen during training.");
        return new ClaimExperimentPredictionResponse(model.Version, score, warnings, Warning);
    }

    private static void Validate(ClaimExperimentInput input)
    {
        if (!input.HasPreAuthorization.HasValue)
            throw new ArgumentException("hasPreAuthorization is required.");
        if (input.DiagnosisCodes is null || input.ServiceCodes is null || input.DiagnosisCodes.Count == 0 || input.ServiceCodes.Count == 0
            || input.DiagnosisCodes.Count > 100 || input.ServiceCodes.Count > 500
            || input.DiagnosisCodes.Concat(input.ServiceCodes).Any(code => string.IsNullOrWhiteSpace(code) || code.Length > 100))
            throw new ArgumentException("Provide nonempty diagnosisCodes and serviceCodes arrays with valid codes (maximum 100 and 500 respectively).");
        if ((input.Age.HasValue && (!double.IsFinite(input.Age.Value) || input.Age < 0 || input.Age > 130))
            || (input.Gross.HasValue && (!double.IsFinite(input.Gross.Value) || input.Gross < 0 || input.Gross > 100000000))
            || (input.Net.HasValue && (!double.IsFinite(input.Net.Value) || input.Net < 0 || input.Net > 100000000)))
            throw new ArgumentException("Age or claim amounts are outside the supported range.");
    }

    internal static ClaimExperimentMetrics Evaluate((bool Actual, double Probability, bool Baseline, int? PayerId)[] predictions)
    {
        int positives = predictions.Count(p => p.Actual);
        int tp = predictions.Count(p => p.Actual && p.Probability >= 0.5);
        int fp = predictions.Count(p => !p.Actual && p.Probability >= 0.5);
        var payers = predictions.Where(p => p.PayerId.HasValue).GroupBy(p => p.PayerId!.Value)
            .Where(group => group.Count() >= 30)
            .Select(group => new ClaimPayerMetrics(group.Key, group.Count(), group.Count(p => p.Actual),
                group.Count(p => (p.Probability >= 0.5) == p.Actual) / (double)group.Count(),
                group.Any(p => p.Actual) ? group.Count(p => p.Actual && p.Probability >= 0.5) / (double)group.Count(p => p.Actual) : null))
            .OrderBy(p => p.PayerId).ToArray();
        var calibration = predictions.GroupBy(p => Math.Min((int)(p.Probability * 10), 9))
            .OrderBy(group => group.Key)
            .Select(group => new ClaimCalibrationBin(group.Key / 10d, (group.Key + 1) / 10d,
                group.Count(), group.Average(p => p.Probability), group.Count(p => p.Actual) / (double)group.Count()))
            .ToArray();
        return new ClaimExperimentMetrics(predictions.Length, predictions.Length - positives, positives,
            predictions.Count(p => (p.Probability >= 0.5) == p.Actual) / (double)predictions.Length,
            tp + fp == 0 ? null : tp / (double)(tp + fp),
            positives == 0 ? null : tp / (double)positives,
            positives == 0 || positives == predictions.Length ? null : ClaimPredictionBaseline.AreaUnderCurve(predictions.Select(p => (p.Actual, p.Probability)).ToArray()),
            predictions.Average(p => Math.Pow(p.Probability - (p.Actual ? 1 : 0), 2)),
            predictions.Count(p => p.Actual == p.Baseline) / (double)predictions.Length, payers, calibration);
    }

    private sealed record ModelArtifact(int SchemaVersion, Guid Version, DateTimeOffset CreatedUtc,
        ClaimExperimentTrainingResponse Training, string[] KnownFeatures);
}
