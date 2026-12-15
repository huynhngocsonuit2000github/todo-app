namespace TodoApp.Api.Contracts;

/// <summary>
/// Request payload for registering a new user account (<c>POST /api/auth/register</c>).
/// </summary>
public sealed record RegisterRequest
{
    public string Email { get; init; } = string.Empty;

    public string Password { get; init; } = string.Empty;

    public bool RememberMe { get; init; }
}

/// <summary>
/// Request payload for authenticating an existing user (<c>POST /api/auth/login</c>).
/// </summary>
public sealed record LoginRequest
{
    public string Email { get; init; } = string.Empty;

    public string Password { get; init; } = string.Empty;

    public bool RememberMe { get; init; }
}

/// <summary>
/// Authenticated user profile summary returned by auth endpoints.
/// </summary>
public sealed record AuthUserDto(
    string Id,
    string Email);

/// <summary>
/// Response payload containing a short-lived JWT access token and session metadata.
/// The refresh token itself is stored exclusively in an HttpOnly cookie.
/// </summary>
public sealed record AuthSessionResponse(
    string AccessToken,
    string TokenType,
    DateTime ExpiresAtUtc,
    DateTime SessionExpiresAtUtc,
    bool RememberMe,
    AuthUserDto User);
