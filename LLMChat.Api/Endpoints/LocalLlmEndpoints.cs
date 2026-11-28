using LLMChat.Api.Models;
using LLMChat.Api.Services;
using Microsoft.AspNetCore.Http.HttpResults;
using OpenAI.Chat;

namespace LLMChat.Api.Endpoints;

public static class LocalLlmEndpoints
{
    public static WebApplication MapLocalLlm(this WebApplication app)
    {
        app.MapPost("/llm/local", HandleAsync)
            .WithName("LocalLlm")
            .WithSummary("Generate a single-turn response from the configured Ollama model.");
        return app;
    }

    private static async Task<Results<Ok<LocalLlmResponse>, BadRequest<ChatErrorResponse>, ProblemHttpResult>> HandleAsync(
        LocalLlmRequest request, [FromKeyedServices("local-ollama")] IChatModel model,
        IConfiguration configuration, ModelRequestTimeouts timeouts, ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Message))
            return TypedResults.BadRequest(new ChatErrorResponse("Message is required."));
        if (request.Message.Length > 24000)
            return TypedResults.BadRequest(new ChatErrorResponse("Message cannot exceed 24000 characters."));

        string? modelName = configuration["LocalChatModelName"];
        if (string.IsNullOrWhiteSpace(modelName)
            && string.Equals(configuration["ChatProvider"], "Ollama", StringComparison.OrdinalIgnoreCase))
            modelName = configuration["ModelName"];
        if (string.IsNullOrWhiteSpace(modelName))
        {
            loggerFactory.CreateLogger("LocalLlm").LogWarning("No local Ollama chat model is configured.");
            return TypedResults.Problem(statusCode: 503, title: "LocalChatModelName is not configured.");
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(timeouts.ChatSeconds));
        try
        {
            var completion = await model.CompleteAsync(modelName,
                [new UserChatMessage(request.Message)], new ChatCompletionOptions(), timeout.Token);
            string response = string.Concat(completion.Content.Select(part => part.Text));
            if (string.IsNullOrWhiteSpace(response))
            {
                loggerFactory.CreateLogger("LocalLlm").LogWarning("Ollama returned no text.");
                return TypedResults.Problem(statusCode: 502, title: "The local model returned no text.");
            }
            return TypedResults.Ok(new LocalLlmResponse(response));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && timeout.IsCancellationRequested)
        {
            loggerFactory.CreateLogger("LocalLlm").LogWarning("Local model request exceeded the {TimeoutSeconds}-second deadline.", timeouts.ChatSeconds);
            return TypedResults.Problem(statusCode: 504, title: "The local model request timed out.");
        }
        catch (ChatFailureException exception)
        {
            return TypedResults.Problem(statusCode: exception.StatusCode, title: exception.Message);
        }
    }
}

public sealed record LocalLlmRequest(string? Message);
public sealed record LocalLlmResponse(string Response);
