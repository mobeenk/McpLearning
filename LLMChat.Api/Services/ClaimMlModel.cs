using Microsoft.ML;
using Microsoft.ML.Data;

namespace LLMChat.Api.Services;

internal static class ClaimMlModel
{
    private const int Dimensions = 16384;
    private static MLContext CreateContext() => new(seed: 42);

    public static (MLContext Context, ITransformer Model, DataViewSchema Schema) Train(
        IReadOnlyList<ClaimPredictionBaseline.ClaimFeatures> rows, string algorithm, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var ml = CreateContext();
        var data = ml.Data.LoadFromEnumerable(rows.Select(ToInput));
        var normalizer = ml.Transforms.NormalizeMeanVariance("NormalizedFeatures", nameof(Input.Features));
        IEstimator<ITransformer> trainer = algorithm switch
        {
            "logistic" => ml.BinaryClassification.Trainers.SdcaLogisticRegression(labelColumnName: nameof(Input.Label), featureColumnName: "NormalizedFeatures"),
            "fastTree" => ml.BinaryClassification.Trainers.FastTree(labelColumnName: nameof(Input.Label), featureColumnName: "NormalizedFeatures"),
            _ => throw new ArgumentException("Algorithm must be logistic or fastTree.")
        };
        var model = normalizer.Append(trainer).Fit(data);
        cancellationToken.ThrowIfCancellationRequested();
        return (ml, model, data.Schema);
    }

    public static double[] Predict(MLContext context, ITransformer model, IReadOnlyList<ClaimPredictionBaseline.ClaimFeatures> rows)
    {
        var engine = context.Model.CreatePredictionEngine<Input, Output>(model);
        var result = new double[rows.Count];
        for (int i = 0; i < rows.Count; i++)
        {
            float value = engine.Predict(ToInput(rows[i])).Probability;
            if (!float.IsFinite(value) || value < 0 || value > 1)
                throw new InvalidDataException("ML.NET returned an invalid score.");
            result[i] = value;
        }
        return result;
    }

    private static Input ToInput(ClaimPredictionBaseline.ClaimFeatures row)
    {
        var slots = new SortedDictionary<int, float>();
        foreach (var feature in ClaimPredictionBaseline.Features(row))
        {
            if (feature.Key == "bias") continue;
            int index = (int)(ClaimPredictionBaseline.FNV1a(feature.Key) % Dimensions);
            slots.TryGetValue(index, out float value);
            slots[index] = value + (float)feature.Value;
        }
        return new Input { Label = row.Rejected, Features = new VBuffer<float>(Dimensions, slots.Count, slots.Values.ToArray(), slots.Keys.ToArray()) };
    }

    internal sealed class Input
    {
        public bool Label { get; set; }
        [VectorType(Dimensions)]
        public VBuffer<float> Features { get; set; }
    }

    internal sealed class Output
    {
        public float Probability { get; set; }
    }
}
