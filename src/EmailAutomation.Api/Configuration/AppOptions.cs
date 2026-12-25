namespace EmailAutomation.Configuration;

public class GraphOptions
{
    public const string SectionName = "Graph";
    public string TenantId { get; set; } = "";
    public string ClientId { get; set; } = "";
    public string ClientSecret { get; set; } = "";
    public string Mailbox { get; set; } = "";
    public string AdminAddress { get; set; } = "";
    public string NotificationUrl { get; set; } = "";
    public string ClientState { get; set; } = "";
    public string Scopes { get; set; } = "https://graph.microsoft.com/.default";
    public string BaseUrl { get; set; } = "https://graph.microsoft.com/v1.0";
    public string? SubscriptionResource { get; set; }
    public int SubscriptionLifetimeHours { get; set; } = 60;

    internal bool HasCredentials => new[] { TenantId, ClientId, ClientSecret, Mailbox }
        .All(value => !string.IsNullOrWhiteSpace(value));

    internal bool HasClientState => !string.IsNullOrWhiteSpace(ClientState) && ClientState.Length <= 128 &&
        !ClientState.StartsWith("CHANGE_ME", StringComparison.OrdinalIgnoreCase);

    internal bool HasWebhookUrl => Uri.TryCreate(NotificationUrl, UriKind.Absolute, out var url) &&
        url.Scheme == Uri.UriSchemeHttps && !url.IsLoopback && url.Host != "your-host.example.com" &&
        string.IsNullOrEmpty(url.Fragment) && string.IsNullOrEmpty(url.UserInfo);
}

public class AiOptions
{
    public const string SectionName = "Ai";
    public string Provider { get; set; } = "OpenAI";
    public string ApiKey { get; set; } = "";
    public string Endpoint { get; set; } = "https://api.openai.com/v1";
    public string Deployment { get; set; } = "gpt-4o-mini";
    public string Model { get; set; } = "gpt-4o-mini";
    public int TimeoutSeconds { get; set; } = 45;
    public int MaxConcurrency { get; set; } = 4;
    public int RequestsPerMinute { get; set; } = 60;
    public decimal InputPricePerMillion { get; set; } = 0.15m;
    public decimal OutputPricePerMillion { get; set; } = 0.60m;
    public int MaxInputCharacters { get; set; } = 8000;
    public int MaxOutputTokens { get; set; } = 300;
    public int CircuitFailureThreshold { get; set; } = 5;
    public int CircuitOpenSeconds { get; set; } = 60;
    public string PromptVersion { get; set; } = "slk-classifier-v2";
    /// <summary>Provider-specific embedding model name. Empty disables embedding matching.</summary>
    public string EmbeddingModel { get; set; } = "text-embedding-3-small";
    public string EmbeddingDeployment { get; set; } = "text-embedding-3-small";
    public decimal EmbeddingPricePerMillion { get; set; } = 0.02m;
}

public class StorageOptions
{
    public const string SectionName = "Storage";
    public string Root { get; set; } = "storage";
}

public class AuthOptions
{
    public const string SectionName = "Auth";
    /// <summary>Dev (X-Dev-Role header) or EntraId (JWT bearer).</summary>
    public string Mode { get; set; } = "Dev";
    public string TenantId { get; set; } = "";
    public string Audience { get; set; } = "";
    public string Issuer { get; set; } = "";
    public string[] ValidRoles { get; set; } = { "Administrator" };
}

public class AutomationOptions
{
    public const string SectionName = "Automation";
    public string ReferencePrefix { get; set; } = "SLK";
    public int ReopenWindowDays { get; set; } = 14;
    public int UrgentTravelWindowHours { get; set; } = 72;
    public int DailyReplyLimitPerSender { get; set; } = 3;
    public int MaxDeliveryCount { get; set; } = 5;
    public int LeaseMinutes { get; set; } = 10;
    public bool AdminAlertsInShadow { get; set; }
    public string DefaultMode { get; set; } = "Shadow";
    public string PolicyVersion { get; set; } = "v1";
    /// <summary>
    /// Minimum cosine similarity for an embedding match. NOT CALIBRATED: cosine scores are not on the same scale as the
    /// keyword score in AutomationRules.MinMatchScore. Measure on labelled emails in Shadow mode before relying on it.
    /// </summary>
    public decimal EmbeddingMinSimilarity { get; set; } = 0.80m;
    /// <summary>Minimum gap between the best and second-best FAQ for an embedding match.</summary>
    public decimal EmbeddingMinMargin { get; set; } = 0.05m;
    public Dictionary<string, int> SlaMinutes { get; set; } = new()
    {
        ["Urgent"] = 30, ["High"] = 240, ["Normal"] = 480, ["Low"] = 1440
    };
}
