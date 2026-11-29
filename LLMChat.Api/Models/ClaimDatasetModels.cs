namespace LLMChat.Api.Models;

public sealed record ClaimBatchRequest(DateOnly? InvoiceDateFrom, DateOnly? InvoiceDateTo);

public sealed record ClaimBatchSummary(Guid BatchId, DateOnly InvoiceDateFrom, DateOnly InvoiceDateTo,
    DateTimeOffset ExtractedAtUtc, int Claims, int Approved, int Rejected, string QuerySha256);

public sealed record ClaimDatasetEvaluationRequest(Guid[]? TrainingBatchIds, Guid[]? HoldoutBatchIds, DateTime Cutoff);

public sealed record ClaimDatasetEvaluationResponse(DateTime Cutoff, IReadOnlyList<ClaimBatchSummary> TrainingBatches,
    IReadOnlyList<ClaimBatchSummary> HoldoutBatches, int TrainingCount, int HoldoutCount,
    int ExcludedTraining, int ExcludedHoldout, IReadOnlyDictionary<string, ClaimExperimentMetrics> ModelComparison,
    string Warning);
