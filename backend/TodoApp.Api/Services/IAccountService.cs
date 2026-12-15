using TodoApp.Api.Contracts;

namespace TodoApp.Api.Services;

public enum AccountResultStatus
{
    Success,
    ValidationError,
    Conflict,
    Unauthorized
}

public sealed record AccountProfileServiceResult(
    AccountResultStatus Status,
    AccountProfileDto? Profile = null,
    string? ErrorMessage = null,
    IReadOnlyDictionary<string, string[]>? ValidationErrors = null);

public sealed record ChangePasswordServiceResult(
    AccountResultStatus Status,
    ChangePasswordResponse? Response = null,
    AuthServiceResult? SessionResult = null,
    string? ErrorMessage = null,
    IReadOnlyDictionary<string, string[]>? ValidationErrors = null);

/// <summary>
/// Manages authenticated user profile viewing/updating and password changes with session revocation.
/// </summary>
public interface IAccountService
{
    Task<AccountProfileServiceResult> GetProfileAsync(
        string userId,
        CancellationToken cancellationToken);

    Task<AccountProfileServiceResult> UpdateProfileAsync(
        string userId,
        UpdateProfileRequest request,
        CancellationToken cancellationToken);

    Task<ChangePasswordServiceResult> ChangePasswordAsync(
        string userId,
        ChangePasswordRequest request,
        string? currentRawRefreshToken,
        CancellationToken cancellationToken);
}
