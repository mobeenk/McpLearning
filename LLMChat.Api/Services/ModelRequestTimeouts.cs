namespace LLMChat.Api.Services;

public sealed record ModelRequestTimeouts(int ChatSeconds, int HealthSeconds)
{
    public static ModelRequestTimeouts FromConfiguration(IConfiguration configuration)
    {
        int chat = configuration.GetValue<int?>("ModelTimeouts:ChatSeconds") ?? 75;
        int health = configuration.GetValue<int?>("ModelTimeouts:HealthSeconds") ?? 30;
        if (chat is < 1 or > 2147483 || health is < 1 or > 2147483)
            throw new InvalidOperationException("ModelTimeouts values must be between 1 and 2147483 seconds.");
        return new ModelRequestTimeouts(chat, health);
    }
}
