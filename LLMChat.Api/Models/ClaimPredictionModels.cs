namespace LLMChat.Api.Models;

public sealed record ClaimBaselineResponse(
    string InvoiceDate,
    int TotalClaims,
    int ApprovedClaims,
    int RejectedClaims,
    IReadOnlyDictionary<string, int> MissingFeatures,
    ClaimBaselineMetrics Metrics,
    string Limitation);

public sealed record ClaimBaselineMetrics(
    int FoldCount,
    double Accuracy,
    double PrecisionRejected,
    double RecallRejected,
    double AreaUnderCurve,
    double BrierScore);
