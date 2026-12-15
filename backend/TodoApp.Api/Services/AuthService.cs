using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using TodoApp.Api.Configuration;
using TodoApp.Api.Contracts;
using TodoApp.Api.Entities;
using TodoApp.Api.Persistence;

namespace TodoApp.Api.Services;

/// <summary>
/// Implements ASP.NET Core Identity authentication, JWT access token generation,
/// and SQLite-backed refresh token rotation with reuse detection.
/// </summary>
public sealed class AuthService : IAuthService
{
    public const string SecurityStampClaimType = "security_stamp";
    private static readonly EmailAddressAttribute EmailValidator = new();

    private readonly UserManager<ApplicationUser> _userManager;
    private readonly TodoDbContext _dbContext;
    private readonly IJwtSigningKeyProvider _signingKeyProvider;
    private readonly TimeProvider _timeProvider;
    private readonly AuthOptions _options;

    public AuthService(
        UserManager<ApplicationUser> userManager,
        TodoDbContext dbContext,
        IJwtSigningKeyProvider signingKeyProvider,
        TimeProvider timeProvider,
        IOptions<AuthOptions> options)
    {
        _userManager = userManager ?? throw new ArgumentNullException(nameof(userManager));
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _signingKeyProvider = signingKeyProvider ?? throw new ArgumentNullException(nameof(signingKeyProvider));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
    }

    public async Task<AuthServiceResult> RegisterAsync(
        RegisterRequest request,
        CancellationToken cancellationToken)
    {
        var validationErrors = ValidateRegisterRequest(request);
        if (validationErrors.Count > 0)
        {
            return new AuthServiceResult(
                AuthResultStatus.ValidationError,
                ValidationErrors: validationErrors);
        }

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var existingUser = await _userManager.FindByEmailAsync(normalizedEmail);
        if (existingUser is not null)
        {
            return new AuthServiceResult(
                AuthResultStatus.Conflict,
                ErrorMessage: "An account with this email already exists.");
        }

        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid().ToString(),
            UserName = normalizedEmail,
            Email = normalizedEmail,
            CreatedAtUtc = nowUtc
        };

        var createResult = await _userManager.CreateAsync(user, request.Password);
        if (!createResult.Succeeded)
        {
            var isDuplicate = createResult.Errors.Any(error =>
                string.Equals(error.Code, nameof(IdentityErrorDescriber.DuplicateEmail), StringComparison.Ordinal) ||
                string.Equals(error.Code, nameof(IdentityErrorDescriber.DuplicateUserName), StringComparison.Ordinal));

            if (isDuplicate)
            {
                return new AuthServiceResult(
                    AuthResultStatus.Conflict,
                    ErrorMessage: "An account with this email already exists.");
            }

            var identityErrors = new Dictionary<string, string[]>
            {
                ["password"] = createResult.Errors.Select(error => error.Description).ToArray()
            };

            return new AuthServiceResult(
                AuthResultStatus.ValidationError,
                ValidationErrors: identityErrors);
        }

        var (session, rawRefreshToken, refreshExpiresAtUtc) =
            await CreateSessionAsync(user, request.RememberMe, nowUtc, cancellationToken);

        return new AuthServiceResult(
            AuthResultStatus.Created,
            Session: session,
            RefreshToken: rawRefreshToken,
            RefreshTokenExpiresAtUtc: refreshExpiresAtUtc);
    }

    public async Task<AuthServiceResult> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken)
    {
        var validationErrors = ValidateLoginRequest(request);
        if (validationErrors.Count > 0)
        {
            return new AuthServiceResult(
                AuthResultStatus.ValidationError,
                ValidationErrors: validationErrors);
        }

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var user = await _userManager.FindByEmailAsync(normalizedEmail);
        if (user is null)
        {
            return new AuthServiceResult(
                AuthResultStatus.Unauthorized,
                ErrorMessage: "Invalid email or password.");
        }

        if (await _userManager.IsLockedOutAsync(user))
        {
            return new AuthServiceResult(
                AuthResultStatus.Unauthorized,
                ErrorMessage: "Account is temporarily locked due to repeated failed login attempts.");
        }

        var passwordValid = await _userManager.CheckPasswordAsync(user, request.Password);
        if (!passwordValid)
        {
            await _userManager.AccessFailedAsync(user);
            return new AuthServiceResult(
                AuthResultStatus.Unauthorized,
                ErrorMessage: "Invalid email or password.");
        }

        await _userManager.ResetAccessFailedCountAsync(user);

        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        var (session, rawRefreshToken, refreshExpiresAtUtc) =
            await CreateSessionAsync(user, request.RememberMe, nowUtc, cancellationToken);

        return new AuthServiceResult(
            AuthResultStatus.Success,
            Session: session,
            RefreshToken: rawRefreshToken,
            RefreshTokenExpiresAtUtc: refreshExpiresAtUtc);
    }

    public async Task<AuthServiceResult> RefreshAsync(
        string? rawRefreshToken,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(rawRefreshToken))
        {
            return new AuthServiceResult(
                AuthResultStatus.Unauthorized,
                ErrorMessage: "Refresh session is missing or expired.");
        }

        var tokenHash = HashToken(rawRefreshToken);
        var existingToken = await _dbContext.RefreshTokens
            .Include(rt => rt.User)
            .SingleOrDefaultAsync(rt => rt.TokenHash == tokenHash, cancellationToken);

        if (existingToken is null)
        {
            return new AuthServiceResult(
                AuthResultStatus.Unauthorized,
                ErrorMessage: "Refresh session is invalid or expired.");
        }

        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;

        if (existingToken.RevokedAtUtc.HasValue)
        {
            await RevokeTokenFamilyAsync(existingToken.FamilyId, nowUtc, "ReuseDetected", cancellationToken);
            return new AuthServiceResult(
                AuthResultStatus.Unauthorized,
                ErrorMessage: "Refresh token reuse detected. Session revoked.");
        }

        if (nowUtc >= existingToken.ExpiresAtUtc || nowUtc >= existingToken.SessionExpiresAtUtc)
        {
            existingToken.RevokedAtUtc = nowUtc;
            existingToken.RevocationReason = "Expired";
            await _dbContext.SaveChangesAsync(cancellationToken);

            return new AuthServiceResult(
                AuthResultStatus.Unauthorized,
                ErrorMessage: "Refresh session has expired.");
        }

        var newRawRefreshToken = GenerateOpaqueToken();
        var newTokenHash = HashToken(newRawRefreshToken);

        existingToken.RevokedAtUtc = nowUtc;
        existingToken.RevocationReason = "Rotated";
        existingToken.ReplacedByTokenHash = newTokenHash;

        var slidingExpiry = ComputeSlidingRefreshExpiry(nowUtc, existingToken.IsPersistent);
        var boundedExpiry = slidingExpiry < existingToken.SessionExpiresAtUtc
            ? slidingExpiry
            : existingToken.SessionExpiresAtUtc;

        var rotatedToken = new RefreshToken
        {
            UserId = existingToken.UserId,
            FamilyId = existingToken.FamilyId,
            TokenHash = newTokenHash,
            CreatedAtUtc = nowUtc,
            ExpiresAtUtc = boundedExpiry,
            SessionExpiresAtUtc = existingToken.SessionExpiresAtUtc,
            IsPersistent = existingToken.IsPersistent
        };

        _dbContext.RefreshTokens.Add(rotatedToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        var (accessToken, accessExpiresAtUtc) = GenerateJwtAccessToken(existingToken.User, nowUtc);
        var session = new AuthSessionResponse(
            AccessToken: accessToken,
            TokenType: "Bearer",
            ExpiresAtUtc: accessExpiresAtUtc,
            SessionExpiresAtUtc: rotatedToken.SessionExpiresAtUtc,
            RememberMe: rotatedToken.IsPersistent,
            User: new AuthUserDto(existingToken.User.Id, existingToken.User.Email ?? string.Empty));

        return new AuthServiceResult(
            AuthResultStatus.Success,
            Session: session,
            RefreshToken: newRawRefreshToken,
            RefreshTokenExpiresAtUtc: rotatedToken.ExpiresAtUtc);
    }

    public async Task LogoutAsync(
        string? rawRefreshToken,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(rawRefreshToken))
        {
            return;
        }

        var tokenHash = HashToken(rawRefreshToken);
        var existingToken = await _dbContext.RefreshTokens
            .AsNoTracking()
            .SingleOrDefaultAsync(rt => rt.TokenHash == tokenHash, cancellationToken);

        if (existingToken is null)
        {
            return;
        }

        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        await RevokeTokenFamilyAsync(existingToken.FamilyId, nowUtc, "Logout", cancellationToken);
    }

    public async Task<int> RevokeAllUserSessionsAsync(
        string userId,
        string reason,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return 0;
        }

        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        var activeTokens = await _dbContext.RefreshTokens
            .Where(rt => rt.UserId == userId && rt.RevokedAtUtc == null)
            .ToListAsync(cancellationToken);

        if (activeTokens.Count == 0)
        {
            return 0;
        }

        var activeSessionCount = activeTokens
            .Where(rt => nowUtc < rt.ExpiresAtUtc && nowUtc < rt.SessionExpiresAtUtc)
            .Select(rt => rt.FamilyId)
            .Distinct(StringComparer.Ordinal)
            .Count();

        foreach (var token in activeTokens)
        {
            token.RevokedAtUtc = nowUtc;
            token.RevocationReason = reason;
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        return activeSessionCount;
    }

    public async Task<AuthServiceResult> IssueSessionAsync(
        ApplicationUser user,
        bool rememberMe,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);

        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        var (session, rawRefreshToken, refreshExpiresAtUtc) =
            await CreateSessionAsync(user, rememberMe, nowUtc, cancellationToken);

        return new AuthServiceResult(
            AuthResultStatus.Success,
            Session: session,
            RefreshToken: rawRefreshToken,
            RefreshTokenExpiresAtUtc: refreshExpiresAtUtc);
    }

    private async Task<(AuthSessionResponse Session, string RawRefreshToken, DateTime RefreshExpiresAtUtc)> CreateSessionAsync(
        ApplicationUser user,
        bool rememberMe,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        var rawRefreshToken = GenerateOpaqueToken();
        var tokenHash = HashToken(rawRefreshToken);
        var familyId = Guid.NewGuid().ToString("N");

        var sessionExpiresAtUtc = rememberMe
            ? nowUtc.AddDays(Math.Max(1, _options.RememberMeDays))
            : nowUtc.AddHours(Math.Max(1, _options.SessionLifetimeHours));

        var slidingExpiry = ComputeSlidingRefreshExpiry(nowUtc, rememberMe);
        var refreshExpiresAtUtc = slidingExpiry < sessionExpiresAtUtc
            ? slidingExpiry
            : sessionExpiresAtUtc;

        var refreshToken = new RefreshToken
        {
            UserId = user.Id,
            FamilyId = familyId,
            TokenHash = tokenHash,
            CreatedAtUtc = nowUtc,
            ExpiresAtUtc = refreshExpiresAtUtc,
            SessionExpiresAtUtc = sessionExpiresAtUtc,
            IsPersistent = rememberMe
        };

        _dbContext.RefreshTokens.Add(refreshToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        var (accessToken, accessExpiresAtUtc) = GenerateJwtAccessToken(user, nowUtc);
        var session = new AuthSessionResponse(
            AccessToken: accessToken,
            TokenType: "Bearer",
            ExpiresAtUtc: accessExpiresAtUtc,
            SessionExpiresAtUtc: sessionExpiresAtUtc,
            RememberMe: rememberMe,
            User: new AuthUserDto(user.Id, user.Email ?? string.Empty));

        return (session, rawRefreshToken, refreshExpiresAtUtc);
    }

    private (string Token, DateTime ExpiresAtUtc) GenerateJwtAccessToken(ApplicationUser user, DateTime nowUtc)
    {
        var accessTokenMinutes = Math.Max(1, _options.AccessTokenMinutes);
        var expiresAtUtc = nowUtc.AddMinutes(accessTokenMinutes);
        var credentials = new SigningCredentials(_signingKeyProvider.GetSigningKey(), SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id),
            new Claim(ClaimTypes.NameIdentifier, user.Id),
            new Claim(JwtRegisteredClaimNames.Email, user.Email ?? string.Empty),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
            new Claim(SecurityStampClaimType, user.SecurityStamp ?? string.Empty)
        };

        var token = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: claims,
            notBefore: nowUtc,
            expires: expiresAtUtc,
            signingCredentials: credentials);

        var serialized = new JwtSecurityTokenHandler().WriteToken(token);
        return (serialized, expiresAtUtc);
    }

    private DateTime ComputeSlidingRefreshExpiry(DateTime nowUtc, bool isPersistent)
    {
        if (!isPersistent)
        {
            return nowUtc.AddHours(Math.Max(1, _options.SessionLifetimeHours));
        }

        var refreshDays = Math.Min(
            Math.Max(1, _options.RefreshTokenDays),
            Math.Max(1, _options.RememberMeDays));
        return nowUtc.AddDays(refreshDays);
    }

    private async Task RevokeTokenFamilyAsync(
        string familyId,
        DateTime nowUtc,
        string reason,
        CancellationToken cancellationToken)
    {
        var activeTokens = await _dbContext.RefreshTokens
            .Where(rt => rt.FamilyId == familyId && rt.RevokedAtUtc == null)
            .ToListAsync(cancellationToken);

        if (activeTokens.Count == 0)
        {
            return;
        }

        foreach (var token in activeTokens)
        {
            token.RevokedAtUtc = nowUtc;
            token.RevocationReason = reason;
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    private static Dictionary<string, string[]> ValidateRegisterRequest(RegisterRequest? request)
    {
        var errors = new Dictionary<string, string[]>();
        if (request is null)
        {
            errors[string.Empty] = ["Request body is required."];
            return errors;
        }

        var email = request.Email?.Trim() ?? string.Empty;
        var emailError = ValidateEmailAddress(email);
        if (emailError is not null)
        {
            errors["email"] = [emailError];
        }

        var passwordErrors = ValidatePasswordStrength(request.Password);
        if (passwordErrors.Count > 0)
        {
            errors["password"] = passwordErrors.ToArray();
        }

        return errors;
    }

    internal static string? ValidateEmailAddress(string? rawEmail)
    {
        var email = rawEmail?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(email))
        {
            return "Email is required.";
        }

        if (email.Length > TodoContractConstants.EmailMaxLength ||
            email.Any(char.IsWhiteSpace) ||
            !EmailValidator.IsValid(email))
        {
            return "Please enter a valid email address.";
        }

        return null;
    }

    internal static List<string> ValidatePasswordStrength(string? rawPassword, string fieldLabel = "Password")
    {
        var password = rawPassword ?? string.Empty;
        var passwordErrors = new List<string>();
        if (string.IsNullOrEmpty(password))
        {
            passwordErrors.Add($"{fieldLabel} is required.");
            return passwordErrors;
        }

        if (password.Length < TodoContractConstants.PasswordMinLength ||
            password.Length > TodoContractConstants.PasswordMaxLength)
        {
            passwordErrors.Add(
                $"{fieldLabel} must be between {TodoContractConstants.PasswordMinLength} and {TodoContractConstants.PasswordMaxLength} characters.");
        }
        if (!password.Any(char.IsLower))
        {
            passwordErrors.Add($"{fieldLabel} must contain at least one lowercase letter.");
        }
        if (!password.Any(char.IsUpper))
        {
            passwordErrors.Add($"{fieldLabel} must contain at least one uppercase letter.");
        }
        if (!password.Any(char.IsDigit))
        {
            passwordErrors.Add($"{fieldLabel} must contain at least one digit.");
        }

        return passwordErrors;
    }

    private static Dictionary<string, string[]> ValidateLoginRequest(LoginRequest? request)
    {
        var errors = new Dictionary<string, string[]>();
        if (request is null)
        {
            errors[string.Empty] = ["Request body is required."];
            return errors;
        }

        var emailError = ValidateEmailAddress(request.Email);
        if (emailError is not null)
        {
            errors["email"] = [emailError];
        }

        if (string.IsNullOrEmpty(request.Password))
        {
            errors["password"] = ["Password is required."];
        }

        return errors;
    }

    private static string GenerateOpaqueToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    internal static string HashToken(string rawToken)
    {
        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawToken));
        return Convert.ToHexString(hashBytes);
    }
}
