using TodoApp.Api.Contracts;

namespace TodoApp.Api.Services;

public enum AuthResultStatus
{
    Success,
    Created,
    ValidationError,
    Conflict,
    Unauthorized
}

public sealed record AuthServiceResult(
    AuthResultStatus Status,
    AuthSessionResponse? Session = null,
    string? RefreshToken = null,
    DateTime? RefreshTokenExpiresAtUtc = null,
    string? ErrorMessage = null,
    IReadOnlyDictionary<string, string[]>? ValidationErrors = null);

/// <summary>
/// Handles account registration, authentication, JWT issuance, and refresh token rotation/revocation.
/// </summary>
public interface IAuthService
{
    Task<AuthServiceResult> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken);

    Task<AuthServiceResult> LoginAsync(LoginRequest request, CancellationToken cancellationToken);

    Task<AuthServiceResult> RefreshAsync(string? rawRefreshToken, CancellationToken cancellationToken);

    Task LogoutAsync(string? rawRefreshToken, CancellationToken cancellationToken);
}
