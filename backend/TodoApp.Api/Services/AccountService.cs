using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TodoApp.Api.Contracts;
using TodoApp.Api.Entities;
using TodoApp.Api.Persistence;

namespace TodoApp.Api.Services;

/// <summary>
/// Implements authenticated user profile management and password changes using ASP.NET Core Identity
/// and <see cref="IAuthService"/> session revocation.
/// </summary>
public sealed partial class AccountService : IAccountService
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly TodoDbContext _dbContext;
    private readonly IAuthService _authService;
    private readonly TimeProvider _timeProvider;

    public AccountService(
        UserManager<ApplicationUser> userManager,
        TodoDbContext dbContext,
        IAuthService authService,
        TimeProvider timeProvider)
    {
        _userManager = userManager ?? throw new ArgumentNullException(nameof(userManager));
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _authService = authService ?? throw new ArgumentNullException(nameof(authService));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<AccountProfileServiceResult> GetProfileAsync(
        string userId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return new AccountProfileServiceResult(
                AccountResultStatus.Unauthorized,
                ErrorMessage: "Authenticated user identity is missing.");
        }

        var user = await _userManager.FindByIdAsync(userId);
        if (user is null)
        {
            return new AccountProfileServiceResult(
                AccountResultStatus.Unauthorized,
                ErrorMessage: "Authenticated user account was not found.");
        }

        var profile = await BuildProfileDtoAsync(user, cancellationToken);
        return new AccountProfileServiceResult(AccountResultStatus.Success, Profile: profile);
    }

    public async Task<AccountProfileServiceResult> UpdateProfileAsync(
        string userId,
        UpdateProfileRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return new AccountProfileServiceResult(
                AccountResultStatus.Unauthorized,
                ErrorMessage: "Authenticated user identity is missing.");
        }

        var validationErrors = ValidateUpdateProfileRequest(request);
        if (validationErrors.Count > 0)
        {
            return new AccountProfileServiceResult(
                AccountResultStatus.ValidationError,
                ValidationErrors: validationErrors);
        }

        var user = await _userManager.FindByIdAsync(userId);
        if (user is null)
        {
            return new AccountProfileServiceResult(
                AccountResultStatus.Unauthorized,
                ErrorMessage: "Authenticated user account was not found.");
        }

        if (request.Email is not null)
        {
            var normalizedEmail = request.Email.Trim().ToLowerInvariant();
            if (!string.Equals(user.Email, normalizedEmail, StringComparison.OrdinalIgnoreCase))
            {
                var existingOwner = await _userManager.FindByEmailAsync(normalizedEmail);
                if (existingOwner is not null &&
                    !string.Equals(existingOwner.Id, user.Id, StringComparison.Ordinal))
                {
                    return new AccountProfileServiceResult(
                        AccountResultStatus.Conflict,
                        ErrorMessage: "An account with this email already exists.");
                }

                user.Email = normalizedEmail;
                user.UserName = normalizedEmail;
                user.EmailConfirmed = false;
            }
        }

        if (request.DisplayName is not null)
        {
            user.DisplayName = request.DisplayName.Trim();
        }

        if (request.PhoneNumber is not null)
        {
            var trimmedPhone = request.PhoneNumber.Trim();
            user.PhoneNumber = trimmedPhone.Length == 0 ? null : trimmedPhone;
        }

        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            return MapIdentityProfileError(updateResult, "profile");
        }

        var profile = await BuildProfileDtoAsync(user, cancellationToken);
        return new AccountProfileServiceResult(AccountResultStatus.Success, Profile: profile);
    }

    public async Task<ChangePasswordServiceResult> ChangePasswordAsync(
        string userId,
        ChangePasswordRequest request,
        string? currentRawRefreshToken,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return new ChangePasswordServiceResult(
                AccountResultStatus.Unauthorized,
                ErrorMessage: "Authenticated user identity is missing.");
        }

        var validationErrors = ValidateChangePasswordRequest(request);
        if (validationErrors.Count > 0)
        {
            return new ChangePasswordServiceResult(
                AccountResultStatus.ValidationError,
                ValidationErrors: validationErrors);
        }

        var user = await _userManager.FindByIdAsync(userId);
        if (user is null)
        {
            return new ChangePasswordServiceResult(
                AccountResultStatus.Unauthorized,
                ErrorMessage: "Authenticated user account was not found.");
        }

        var rememberMe = request.RememberMe;
        if (!string.IsNullOrWhiteSpace(currentRawRefreshToken))
        {
            var tokenHash = AuthService.HashToken(currentRawRefreshToken);
            var existingSession = await _dbContext.RefreshTokens
                .AsNoTracking()
                .Where(rt => rt.TokenHash == tokenHash && rt.UserId == user.Id)
                .Select(rt => new { rt.IsPersistent })
                .SingleOrDefaultAsync(cancellationToken);

            if (existingSession is not null)
            {
                rememberMe = existingSession.IsPersistent;
            }
        }

        var previousStamp = user.SecurityStamp;
        var changeResult = await _userManager.ChangePasswordAsync(
            user,
            request.CurrentPassword,
            request.NewPassword);

        if (!changeResult.Succeeded)
        {
            var isPasswordMismatch = changeResult.Errors.Any(error =>
                string.Equals(error.Code, nameof(IdentityErrorDescriber.PasswordMismatch), StringComparison.Ordinal));

            if (isPasswordMismatch)
            {
                return new ChangePasswordServiceResult(
                    AccountResultStatus.ValidationError,
                    ValidationErrors: new Dictionary<string, string[]>
                    {
                        ["currentPassword"] = ["Current password is incorrect."]
                    });
            }

            return new ChangePasswordServiceResult(
                AccountResultStatus.ValidationError,
                ValidationErrors: new Dictionary<string, string[]>
                {
                    ["newPassword"] = changeResult.Errors.Select(e => e.Description).ToArray()
                });
        }

        // Ensure SecurityStamp rotated so all prior JWT access tokens are rejected immediately.
        if (string.Equals(previousStamp, user.SecurityStamp, StringComparison.Ordinal))
        {
            await _userManager.UpdateSecurityStampAsync(user);
        }

        var revokedSessionCount = await _authService.RevokeAllUserSessionsAsync(
            user.Id,
            "PasswordChanged",
            cancellationToken);

        var sessionResult = await _authService.IssueSessionAsync(
            user,
            rememberMe,
            cancellationToken);

        var response = new ChangePasswordResponse(
            Message: "Password changed successfully. Prior sessions have been revoked.",
            RevokedSessionCount: revokedSessionCount,
            Session: sessionResult.Session!);

        return new ChangePasswordServiceResult(
            AccountResultStatus.Success,
            Response: response,
            SessionResult: sessionResult);
    }

    private async Task<AccountProfileDto> BuildProfileDtoAsync(
        ApplicationUser user,
        CancellationToken cancellationToken)
    {
        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        var activeSessionCount = await _dbContext.RefreshTokens
            .AsNoTracking()
            .Where(rt =>
                rt.UserId == user.Id &&
                rt.RevokedAtUtc == null &&
                rt.ExpiresAtUtc > nowUtc &&
                rt.SessionExpiresAtUtc > nowUtc)
            .Select(rt => rt.FamilyId)
            .Distinct()
            .CountAsync(cancellationToken);

        return new AccountProfileDto(
            Id: user.Id,
            Email: user.Email ?? string.Empty,
            DisplayName: user.DisplayName ?? string.Empty,
            PhoneNumber: user.PhoneNumber,
            CreatedAtUtc: TodoDeadlineConventions.NormalizeToUtc(user.CreatedAtUtc),
            ActiveSessionCount: activeSessionCount);
    }

    private static AccountProfileServiceResult MapIdentityProfileError(
        IdentityResult result,
        string fallbackField)
    {
        var isDuplicate = result.Errors.Any(error =>
            string.Equals(error.Code, nameof(IdentityErrorDescriber.DuplicateEmail), StringComparison.Ordinal) ||
            string.Equals(error.Code, nameof(IdentityErrorDescriber.DuplicateUserName), StringComparison.Ordinal));

        if (isDuplicate)
        {
            return new AccountProfileServiceResult(
                AccountResultStatus.Conflict,
                ErrorMessage: "An account with this email already exists.");
        }

        return new AccountProfileServiceResult(
            AccountResultStatus.ValidationError,
            ValidationErrors: new Dictionary<string, string[]>
            {
                [fallbackField] = result.Errors.Select(e => e.Description).ToArray()
            });
    }

    private static Dictionary<string, string[]> ValidateUpdateProfileRequest(UpdateProfileRequest? request)
    {
        var errors = new Dictionary<string, string[]>();
        if (request is null)
        {
            errors[string.Empty] = ["Request body is required."];
            return errors;
        }

        if (request.DisplayName is not null)
        {
            var trimmedDisplayName = request.DisplayName.Trim();
            if (trimmedDisplayName.Length > TodoContractConstants.DisplayNameMaxLength)
            {
                errors["displayName"] =
                [
                    $"Display name must not exceed {TodoContractConstants.DisplayNameMaxLength} characters."
                ];
            }
        }

        if (request.Email is not null)
        {
            var emailError = AuthService.ValidateEmailAddress(request.Email);
            if (emailError is not null)
            {
                errors["email"] = [emailError];
            }
        }

        if (request.PhoneNumber is not null)
        {
            var trimmedPhone = request.PhoneNumber.Trim();
            if (trimmedPhone.Length > 0)
            {
                if (trimmedPhone.Length > TodoContractConstants.PhoneNumberMaxLength ||
                    !PhoneNumberRegex().IsMatch(trimmedPhone) ||
                    trimmedPhone.Count(char.IsDigit) < 5)
                {
                    errors["phoneNumber"] =
                    [
                        $"Phone number must be a valid phone number up to {TodoContractConstants.PhoneNumberMaxLength} characters."
                    ];
                }
            }
        }

        return errors;
    }

    private static Dictionary<string, string[]> ValidateChangePasswordRequest(ChangePasswordRequest? request)
    {
        var errors = new Dictionary<string, string[]>();
        if (request is null)
        {
            errors[string.Empty] = ["Request body is required."];
            return errors;
        }

        if (string.IsNullOrEmpty(request.CurrentPassword))
        {
            errors["currentPassword"] = ["Current password is required."];
        }

        var newPasswordErrors = AuthService.ValidatePasswordStrength(request.NewPassword, "New password");
        if (newPasswordErrors.Count == 0 &&
            string.Equals(request.CurrentPassword, request.NewPassword, StringComparison.Ordinal))
        {
            newPasswordErrors.Add("New password must be different from your current password.");
        }

        if (newPasswordErrors.Count > 0)
        {
            errors["newPassword"] = newPasswordErrors.ToArray();
        }

        return errors;
    }

    [GeneratedRegex(@"^\+?[\d\s\-().]+$", RegexOptions.CultureInvariant)]
    private static partial Regex PhoneNumberRegex();
}
