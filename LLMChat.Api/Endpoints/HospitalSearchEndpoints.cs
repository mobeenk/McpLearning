using System.Text.Json;
using LLMChat.Api.Models;
using LLMChat.Api.Services;
using Microsoft.AspNetCore.Http.HttpResults;
using Npgsql;

namespace LLMChat.Api.Endpoints;

public static class HospitalSearchEndpoints
{
    public static WebApplication MapHospitalSearch(this WebApplication app)
    {
        app.MapPost("/hospital/encounters/search", HandleAsync)
            .WithName("SearchHospitalEncounters")
            .WithSummary("Find similar synthetic encounters; not for clinical use.");
        return app;
    }

    private static async Task<Results<Ok<HospitalSearchResponse>, BadRequest<ChatErrorResponse>, ProblemHttpResult>> HandleAsync(
        HospitalSearchRequest request, HospitalEncounterSearch search,
        ILoggerFactory loggerFactory, HttpResponse response, CancellationToken cancellationToken)
    {
        response.Headers.CacheControl = "no-store";
        if (string.IsNullOrWhiteSpace(request.Presentation))
            return TypedResults.BadRequest(new ChatErrorResponse("Presentation is required."));
        if (request.Presentation.Length > 24000)
            return TypedResults.BadRequest(new ChatErrorResponse("Presentation cannot exceed 24000 characters."));

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(75));
        var logger = loggerFactory.CreateLogger("HospitalSearch");
        try
        {
            return TypedResults.Ok(await search.SearchAsync(request.Presentation, syntheticOnly: false, timeout.Token));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && timeout.IsCancellationRequested)
        {
            logger.LogWarning("Hospital encounter search exceeded the 75-second deadline.");
            return TypedResults.Problem(statusCode: 504, title: "The hospital encounter search timed out.");
        }
        catch (ChatFailureException exception)
        {
            logger.LogWarning("Hospital search failed (HTTP {StatusCode}).", exception.StatusCode);
            return TypedResults.Problem(statusCode: exception.StatusCode, title: exception.Message);
        }
        catch (NpgsqlException exception)
        {
            logger.LogError("Hospital database search failed. Type={ErrorType}, SqlState={SqlState}, InnerType={InnerType}.",
                exception.GetType().Name, exception.SqlState, exception.InnerException?.GetType().Name);
            return TypedResults.Problem(statusCode: 503, title: "The hospital knowledge database is unavailable.");
        }
        catch (InvalidDataException exception)
        {
            logger.LogWarning("Hospital search failed validation ({ErrorType}).", exception.GetType().Name);
            return TypedResults.Problem(statusCode: 502, title: "The embedding provider returned invalid data.");
        }
    }
}

public sealed record HospitalSearchRequest(string? Presentation);
public sealed record HospitalEncounterMatch(long EncounterId, string RetrievalText, JsonElement CaseData, double Similarity);
public sealed record HospitalSearchResponse(string EmbeddingModel, IReadOnlyList<HospitalEncounterMatch> Matches);
