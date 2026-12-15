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

/// <summary>
/// Authenticated user's personal profile and account security summary (<c>GET /api/account/me</c>).
/// </summary>
public sealed record AccountProfileDto(
    string Id,
    string Email,
    string DisplayName,
    string? PhoneNumber,
    DateTime CreatedAtUtc,
    int ActiveSessionCount);

/// <summary>
/// Request payload for updating the authenticated user's profile (<c>PUT /api/account/profile</c>).
/// </summary>
public sealed record UpdateProfileRequest
{
    public string? DisplayName { get; init; }

    public string? Email { get; init; }

    public string? PhoneNumber { get; init; }
}

/// <summary>
/// Request payload for changing the authenticated user's password (<c>POST /api/account/change-password</c>).
/// </summary>
public sealed record ChangePasswordRequest
{
    public string CurrentPassword { get; init; } = string.Empty;

    public string NewPassword { get; init; } = string.Empty;

    public bool RememberMe { get; init; }
}

/// <summary>
/// Response payload returned after a successful password change and prior session revocation.
/// </summary>
public sealed record ChangePasswordResponse(
    string Message,
    int RevokedSessionCount,
    AuthSessionResponse Session);
