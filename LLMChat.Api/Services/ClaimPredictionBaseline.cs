using System.Data;
using System.Globalization;
using System.Text;
using System.Text.Json;
using LLMChat.Api.Models;
using Microsoft.Data.SqlClient;

namespace LLMChat.Api.Services;

public sealed class ClaimPredictionBaseline(IConfiguration configuration, IHostEnvironment environment, ILogger<ClaimPredictionBaseline> logger)
{
    public async Task<ClaimBaselineResponse> AnalyzeAsync(CancellationToken cancellationToken)
    {
        var rows = await ReadRowsAsync(cancellationToken);
        var missing = new Dictionary<string, int>
        {
            ["PayerID"] = rows.Count(row => row.PayerId is null),
            ["PayerPolicyId"] = rows.Count(row => row.PolicyId is null),
            ["ClinicID"] = rows.Count(row => row.ClinicId is null),
            ["DoctorID"] = rows.Count(row => row.DoctorId is null),
            ["AdmissionSpecialty"] = rows.Count(row => row.SpecialtyId is null),
            ["PreAuthNo"] = rows.Count(row => string.IsNullOrWhiteSpace(row.PreAuthNo)),
            ["PatientAgeAtEncounter"] = rows.Count(row => row.Age is null),
            ["Diagnoses"] = rows.Count(row => row.DiagnosisCodes.Count == 0),
            ["ClaimServices"] = rows.Count(row => row.ServiceCodes.Count == 0)
        };

        var metrics = CrossValidate(rows, foldCount: 5, cancellationToken);
        logger.LogInformation("Claim baseline evaluated {ClaimCount} claims: {ApprovedCount} approved and {RejectedCount} rejected.",
            rows.Count, rows.Count(row => !row.Rejected), rows.Count(row => row.Rejected));
        return new ClaimBaselineResponse("2026-10-29", rows.Count,
            rows.Count(row => !row.Rejected), rows.Count(row => row.Rejected), missing, metrics,
            "Exploratory baseline using the final claim state. It does not represent pre-submission prediction because modified claims may contain final-state changes.");
    }

    internal async Task<List<ClaimFeatures>> ReadRowsAsync(CancellationToken cancellationToken,
        DateOnly? invoiceDateFrom = null, DateOnly? invoiceDateTo = null)
    {
        DateOnly from = invoiceDateFrom ?? new DateOnly(2026, 10, 29);
        DateOnly to = invoiceDateTo ?? new DateOnly(2026, 10, 29);
        if (to < from || to.DayNumber - from.DayNumber > 6 || to == DateOnly.MaxValue)
            throw new ArgumentException("Invoice dates must be ordered and cover at most seven inclusive days.");
        string connectionString = configuration.GetConnectionString("ZyklusCoreConnection")
            ?? throw new InvalidOperationException("ZyklusCoreConnection is missing.");
        string queryPath = Path.Combine(environment.ContentRootPath, "ClaimPrediction", "claim-baseline.sql");
        if (!File.Exists(queryPath)) throw new InvalidOperationException("The claim baseline SQL query is missing.");

        var rows = new List<ClaimFeatures>();
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(await File.ReadAllTextAsync(queryPath, cancellationToken), connection)
        {
            CommandTimeout = 180
        };
        command.Parameters.Add("@InvoiceDateFrom", SqlDbType.Date).Value = from.ToDateTime(TimeOnly.MinValue);
        command.Parameters.Add("@InvoiceDateTo", SqlDbType.Date).Value = to.ToDateTime(TimeOnly.MinValue);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            int status = Convert.ToInt32(reader.GetValue(reader.GetOrdinal("ClaimStatus")), CultureInfo.InvariantCulture);
            if (status is not (9 or 71)) continue;
            string claimId = reader.GetValue(reader.GetOrdinal("ClaimID")).ToString()!;
            rows.Add(new ClaimFeatures(claimId,
                status == 71,
                ReadInt(reader, "PayerID"),
                ReadInt(reader, "PayerPolicyId"),
                ReadInt(reader, "ClinicID"),
                ReadInt(reader, "DoctorID"),
                ReadInt(reader, "AdmissionSpecialty"),
                ReadInt(reader, "ClaimType"),
                ReadInt(reader, "PatientGender"),
                ReadInt(reader, "VisitType"),
                ReadNullableDouble(reader, "PatientAgeAtEncounter"),
                ReadNullableDouble(reader, "GrossAmount"),
                ReadNullableDouble(reader, "NetAmount"),
                ReadString(reader, "PreAuthNo"),
                ReadJsonCodes(reader, "Diagnoses", "DiagnosisCode"),
                ReadJsonCodes(reader, "ClaimServices", "ServiceCode"),
                ReadDate(reader, "SubmittedOn"), ReadDate(reader, "ResponseReceivedOn")));
        }
        if (rows.Select(row => row.ClaimId).Distinct(StringComparer.Ordinal).Count() != rows.Count)
            throw new InvalidDataException("The claim query returned duplicate claim IDs; cannot evaluate duplicated claims.");
        return rows;
    }

    private static ClaimBaselineMetrics CrossValidate(IReadOnlyList<ClaimFeatures> rows, int foldCount, CancellationToken cancellationToken)
    {
        var predictions = new List<(bool Actual, double Probability)>();
        for (int fold = 0; fold < foldCount; fold++)
        {
            var train = new List<ClaimFeatures>();
            var test = new List<ClaimFeatures>();
            foreach (var row in rows)
            {
                uint hash = FNV1a(row.ClaimId);
                if (hash % foldCount == fold) test.Add(row); else train.Add(row);
            }
            if (train.Count == 0 || test.Count == 0) continue;

            if (!train.Any(row => row.Rejected) || !train.Any(row => !row.Rejected))
                throw new InvalidOperationException("Each training fold must contain both claim outcomes.");
            var model = ClaimMlModel.Train(train, "logistic", cancellationToken);
            var scores = ClaimMlModel.Predict(model.Context, model.Model, test);
            for (int i = 0; i < test.Count; i++)
                predictions.Add((test[i].Rejected, scores[i]));
        }

        int truePositive = predictions.Count(p => p.Actual && p.Probability >= 0.5);
        int falsePositive = predictions.Count(p => !p.Actual && p.Probability >= 0.5);
        int falseNegative = predictions.Count(p => p.Actual && p.Probability < 0.5);
        double accuracy = predictions.Count(p => (p.Probability >= 0.5) == p.Actual) / (double)Math.Max(1, predictions.Count);
        double precision = truePositive / (double)Math.Max(1, truePositive + falsePositive);
        double recall = truePositive / (double)Math.Max(1, truePositive + falseNegative);
        double brier = predictions.Count == 0 ? 1 : predictions.Average(p => Math.Pow(p.Probability - (p.Actual ? 1 : 0), 2));
        return new ClaimBaselineMetrics(predictions.Count == 0 ? 0 : foldCount,
            accuracy, precision, recall, AreaUnderCurve(predictions), brier);
    }

    internal static Dictionary<string, double> Features(ClaimFeatures row)
    {
        var features = new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["bias"] = 1,
            ["payer=" + row.PayerId] = 1,
            ["policy=" + row.PolicyId] = 1,
            ["clinic=" + row.ClinicId] = 1,
            ["doctor=" + row.DoctorId] = 1,
            ["specialty=" + row.SpecialtyId] = 1,
            ["claimType=" + row.ClaimType] = 1,
            ["gender=" + row.Gender] = 1,
            ["visit=" + row.VisitType] = 1,
            ["preauth=" + !string.IsNullOrWhiteSpace(row.PreAuthNo)] = 1,
            ["age"] = (row.Age ?? 0) / 100d,
            ["gross"] = (row.Gross ?? 0) / 10000d,
            ["net"] = (row.Net ?? 0) / 10000d
        };
        foreach (string code in row.DiagnosisCodes) features["diagnosis=" + code] = 1;
        foreach (string code in row.ServiceCodes) features["service=" + code] = 1;
        return features;
    }

    internal static double AreaUnderCurve(IReadOnlyList<(bool Actual, double Probability)> predictions)
    {
        var sorted = predictions.OrderBy(p => p.Probability).ToArray();
        long positives = sorted.LongCount(p => p.Actual);
        long negatives = sorted.Length - positives;
        if (positives == 0 || negatives == 0) return 0.5;
        double rankSum = 0;
        for (int start = 0; start < sorted.Length;)
        {
            int end = start + 1;
            while (end < sorted.Length && sorted[end].Probability == sorted[start].Probability) end++;
            double averageRank = (start + 1d + end) / 2;
            for (int i = start; i < end; i++) if (sorted[i].Actual) rankSum += averageRank;
            start = end;
        }
        return (rankSum - positives * (positives + 1d) / 2) / ((double)positives * negatives);
    }

    private static int? ReadInt(SqlDataReader reader, string name)
    {
        int ordinal = reader.GetOrdinal(name);
        return reader.IsDBNull(ordinal) ? null : Convert.ToInt32(reader.GetValue(ordinal), CultureInfo.InvariantCulture);
    }

    private static double? ReadNullableDouble(SqlDataReader reader, string name)
    {
        int ordinal = reader.GetOrdinal(name);
        return reader.IsDBNull(ordinal) ? null : Convert.ToDouble(reader.GetValue(ordinal), CultureInfo.InvariantCulture);
    }

    private static string? ReadString(SqlDataReader reader, string name)
    {
        int ordinal = reader.GetOrdinal(name);
        return reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
    }

    private static DateTime? ReadDate(SqlDataReader reader, string name)
    {
        int ordinal = reader.GetOrdinal(name);
        return reader.IsDBNull(ordinal) ? null : Convert.ToDateTime(reader.GetValue(ordinal), CultureInfo.InvariantCulture);
    }

    private static IReadOnlyList<string> ReadJsonCodes(SqlDataReader reader, string name, string codeName)
    {
        int ordinal = reader.GetOrdinal(name);
        if (reader.IsDBNull(ordinal)) return [];
        using JsonDocument document = JsonDocument.Parse(reader.GetString(ordinal));
        if (document.RootElement.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException($"{name} must be a JSON array.");
        return document.RootElement.EnumerateArray()
            .Select(element => element.TryGetProperty(codeName, out var code) && code.ValueKind == JsonValueKind.String ? code.GetString() : null)
            .Where(code => !string.IsNullOrWhiteSpace(code))
            .Select(code => code!)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    internal static uint FNV1a(string value)
    {
        const uint offset = 2166136261;
        const uint prime = 16777619;
        uint hash = offset;
        foreach (byte b in Encoding.UTF8.GetBytes(value)) { hash ^= b; hash *= prime; }
        return hash;
    }

    internal sealed record ClaimFeatures(string ClaimId, bool Rejected, int? PayerId, int? PolicyId,
        int? ClinicId, int? DoctorId, int? SpecialtyId, int? ClaimType, int? Gender, int? VisitType,
        double? Age, double? Gross, double? Net, string? PreAuthNo,
        IReadOnlyList<string> DiagnosisCodes, IReadOnlyList<string> ServiceCodes,
        DateTime? SubmittedOn, DateTime? ResponseReceivedOn);
}
