using System.Net;
using LLMChat.Api.Models;
using LLMChat.Api.Services;

namespace LLMChat.Api.Endpoints;

public static class ClaimPredictionEndpoints
{
    public static WebApplication MapClaimPrediction(this WebApplication app)
    {
        app.MapPost("/claim-prediction/baseline", AnalyzeAsync)
            .WithName("ClaimPredictionBaseline")
            .WithSummary("Run the exploratory claim approval/rejection baseline for 2026-10-29.");
        if (app.Configuration.GetValue<bool>("ClaimPrediction:ExperimentalEnabled"))
        {
            var group = app.MapGroup("/claim-prediction/experiment")
                .AddEndpointFilter(async (context, next) =>
                {
                    var remote = context.HttpContext.Connection.RemoteIpAddress;
                    if (remote is null || !IPAddress.IsLoopback(remote)) return Results.StatusCode(403);
                    context.HttpContext.Response.Headers.CacheControl = "no-store";
                    return await next(context);
                });
            group.MapPost("/train", TrainAsync);
            group.MapPost("/predict", PredictAsync);
            group.MapPost("/batches", ExtractBatchAsync);
            group.MapPost("/evaluate-batches", EvaluateBatchesAsync);
        }
        return app;
    }

    private static async Task<IResult> AnalyzeAsync(
        ClaimPredictionBaseline baseline,
        CancellationToken cancellationToken)
    {
        ClaimBaselineResponse result = await baseline.AnalyzeAsync(cancellationToken);
        return Results.Ok(result);
    }

    private static async Task<IResult> TrainAsync(ClaimExperimentTrainingRequest request,
        ClaimPredictionExperiment experiment, CancellationToken cancellationToken)
    {
        try { return Results.Ok(await experiment.TrainAsync(request, cancellationToken)); }
        catch (ArgumentException exception) { return Results.BadRequest(new { error = exception.Message }); }
        catch (InvalidOperationException exception) { return Results.BadRequest(new { error = exception.Message }); }
    }

    private static async Task<IResult> PredictAsync(ClaimExperimentInput request,
        ClaimPredictionExperiment experiment, CancellationToken cancellationToken)
    {
        try { return Results.Ok(await experiment.PredictAsync(request, cancellationToken)); }
        catch (ArgumentException exception) { return Results.BadRequest(new { error = exception.Message }); }
        catch (InvalidOperationException exception) { return Results.Conflict(new { error = exception.Message }); }
    }

    private static async Task<IResult> ExtractBatchAsync(ClaimBatchRequest request,
        ClaimDatasetService datasets, CancellationToken cancellationToken)
    {
        try { return Results.Ok(await datasets.ExtractAsync(request, cancellationToken)); }
        catch (ArgumentException exception) { return Results.BadRequest(new { error = exception.Message }); }
        catch (InvalidOperationException exception) { return Results.BadRequest(new { error = exception.Message }); }
    }

    private static async Task<IResult> EvaluateBatchesAsync(ClaimDatasetEvaluationRequest request,
        ClaimDatasetService datasets, CancellationToken cancellationToken)
    {
        try { return Results.Ok(await datasets.EvaluateAsync(request, cancellationToken)); }
        catch (ArgumentException exception) { return Results.BadRequest(new { error = exception.Message }); }
        catch (InvalidOperationException exception) { return Results.BadRequest(new { error = exception.Message }); }
    }
}
