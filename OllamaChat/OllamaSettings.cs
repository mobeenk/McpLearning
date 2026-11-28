using System.Text.Json;

internal sealed record OllamaSettings(Uri Endpoint, string Model, int TimeoutSeconds, double Temperature, int NumPredict,
    string Provider, string? ApiKey)
{
    public static OllamaSettings Load(string path, string? profile = null) => Parse(File.ReadAllText(path), profile);

    // The profile is a section name. OpenAI uses the OpenAI protocol; every other section is Ollama-style.
    internal static OllamaSettings Parse(string json, string? profile = null)
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var configuration = JsonSerializer.Deserialize<Configuration>(json, options)
            ?? throw new InvalidOperationException("appsettings.json must contain a configuration object.");
        var provider = string.IsNullOrWhiteSpace(profile) ? configuration.Provider ?? "Ollama" : profile;
        var isOpenAi = provider.Equals("OpenAI", StringComparison.OrdinalIgnoreCase);

        ProviderConfiguration? selected = null;
        using (var document = JsonDocument.Parse(json))
        {
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.Object
                    && property.Name.Equals(provider, StringComparison.OrdinalIgnoreCase))
                {
                    selected = property.Value.Deserialize<ProviderConfiguration>(options);
                    break;
                }
            }
        }
        if (selected is null)
            throw new InvalidOperationException($"appsettings.json must contain a {provider} section.");

        if (string.IsNullOrWhiteSpace(selected.Endpoint)
            || !Uri.TryCreate(selected.Endpoint, UriKind.Absolute, out var endpoint)
            || (endpoint.Scheme != Uri.UriSchemeHttp && endpoint.Scheme != Uri.UriSchemeHttps)
            || !string.IsNullOrEmpty(endpoint.Query) || !string.IsNullOrEmpty(endpoint.Fragment)
            || !string.IsNullOrEmpty(endpoint.UserInfo))
            throw new InvalidOperationException($"{provider} endpoint must be an absolute HTTP or HTTPS URL without credentials, a query, or a fragment.");
        if (isOpenAi && endpoint.Scheme != Uri.UriSchemeHttps)
            throw new InvalidOperationException("OpenAI endpoint must use HTTPS to protect the API key.");
        if (isOpenAi && string.IsNullOrWhiteSpace(selected.ApiKey))
            throw new InvalidOperationException("OpenAI apiKey must not be empty.");
        if (string.IsNullOrWhiteSpace(selected.Model))
            throw new InvalidOperationException($"{provider} model must not be empty.");
        if (selected.TimeoutSeconds is not (> 0 and <= 2147483))
            throw new InvalidOperationException($"{provider} timeoutSeconds must be between 1 and 2147483.");
        if (selected.Temperature is null || !double.IsFinite(selected.Temperature.Value) || selected.Temperature < 0)
            throw new InvalidOperationException($"{provider} temperature must be a non-negative number.");
        var tokens = isOpenAi ? selected.MaxTokens : selected.NumPredict;
        if (tokens is null || (isOpenAi && tokens <= 0))
            throw new InvalidOperationException(isOpenAi ? "OpenAI maxTokens must be positive." : "Ollama numPredict is required.");

        if (!isOpenAi && !endpoint.AbsolutePath.EndsWith('/'))
            endpoint = new Uri(endpoint.AbsoluteUri + "/");

        return new OllamaSettings(endpoint, selected.Model, selected.TimeoutSeconds.Value,
            selected.Temperature.Value, tokens.Value, isOpenAi ? "OpenAI" : "Ollama", selected.ApiKey);
    }

    private sealed record Configuration(string? Provider);
    private sealed record ProviderConfiguration(string? Endpoint, string? Model, int? TimeoutSeconds,
        double? Temperature, int? NumPredict, int? MaxTokens, string? ApiKey);
}
