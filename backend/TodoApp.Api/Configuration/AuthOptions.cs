namespace TodoApp.Api.Configuration;

/// <summary>
/// Strongly typed configuration options for ASP.NET Core Identity, JWT tokens, refresh cookies, and auth rate limiting.
/// </summary>
public sealed class AuthOptions
{
    public const string SectionName = "Auth";
    public const string RefreshCookieName = "todoapp_refresh";
    public const string CsrfCookieName = "todoapp_csrf";
    public const string CsrfHeaderName = "X-CSRF-TOKEN";
    public const string AuthRateLimitPolicyName = "AuthEndpoints";

    public string Issuer { get; set; } = "TodoApp.Api";

    public string Audience { get; set; } = "TodoApp.Web";

    public string SigningKey { get; set; } = string.Empty;

    public int AccessTokenMinutes { get; set; } = 15;

    public int RefreshTokenDays { get; set; } = 7;

    public int RememberMeDays { get; set; } = 14;

    public int SessionLifetimeHours { get; set; } = 12;

    public int RateLimitPermitCount { get; set; } = 20;

    public int RateLimitWindowSeconds { get; set; } = 60;

    public bool UseSecureCookies { get; set; }
}
