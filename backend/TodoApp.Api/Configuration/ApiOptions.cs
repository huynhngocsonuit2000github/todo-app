namespace TodoApp.Api.Configuration;

/// <summary>
/// Strongly typed configuration options for the TodoApp API host.
/// </summary>
public sealed class ApiOptions
{
    public const string SectionName = "Api";
    public const string CorsPolicyName = "DefaultCorsPolicy";

    public string ApplicationName { get; set; } = "TodoApp.Api";

    public CorsSettings Cors { get; set; } = new();
}

/// <summary>
/// Cross-origin resource sharing settings for frontend clients.
/// </summary>
public sealed class CorsSettings
{
    public string[] AllowedOrigins { get; set; } = new[] { "http://localhost:4200" };
}
