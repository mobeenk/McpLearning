namespace LLMChat.Api.Models;

public sealed record ClaimExperimentTrainingRequest(DateTime? Cutoff, bool AllowRandomValidation = false,
    DateOnly? InvoiceDateFrom = null, DateOnly? InvoiceDateTo = null, string Algorithm = "logistic");

public sealed record ClaimExperimentInput(
    int? PayerId, int? PolicyId, int? ClinicId, int? DoctorId, int? SpecialtyId,
    int? ClaimType, int? Gender, int? VisitType, double? Age, double? Gross, double? Net,
    bool? HasPreAuthorization, IReadOnlyList<string>? DiagnosisCodes, IReadOnlyList<string>? ServiceCodes);

public sealed record ClaimExperimentMetrics(int Count, int Approved, int Rejected,
    double Accuracy, double? PrecisionRejected, double? RecallRejected, double? AreaUnderCurve,
    double BrierScore, double MajorityBaselineAccuracy, IReadOnlyList<ClaimPayerMetrics> Payers,
    IReadOnlyList<ClaimCalibrationBin> Calibration);

public sealed record ClaimCalibrationBin(double LowerBound, double UpperBound, int Count,
    double MeanScore, double RejectionRate);

public sealed record ClaimPayerMetrics(int PayerId, int Count, int Rejected, double Accuracy, double? RecallRejected);

public sealed record ClaimExperimentTrainingResponse(Guid ModelVersion, string ValidationMode, DateTime? Cutoff,
    int TrainingCount, int TrainingApproved, int TrainingRejected, int ExcludedCount,
    ClaimExperimentMetrics Evaluation, string Warning, DateOnly InvoiceDateFrom, DateOnly InvoiceDateTo,
    string Algorithm, IReadOnlyDictionary<string, ClaimExperimentMetrics> ModelComparison);

public sealed record ClaimExperimentPredictionResponse(Guid ModelVersion, double RejectionScore,
    IReadOnlyList<string> InputWarnings, string Warning);
