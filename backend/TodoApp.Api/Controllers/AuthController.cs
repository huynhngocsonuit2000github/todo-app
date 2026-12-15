using System.Diagnostics;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using TodoApp.Api.Configuration;
using TodoApp.Api.Contracts;
using TodoApp.Api.Services;

namespace TodoApp.Api.Controllers;

/// <summary>
/// Exposes registration, login, refresh token rotation, logout, and current-user endpoints (<c>/api/auth/*</c>).
/// </summary>
[ApiController]
[TodoValidationProblemFilter]
[Route(TodoApiRoutes.Auth)]
[EnableRateLimiting(AuthOptions.AuthRateLimitPolicyName)]
public sealed class AuthController : ControllerBase
{
    private const string ProblemJsonMediaType = "application/problem+json";

    private readonly IAuthService _authService;
    private readonly AuthOptions _authOptions;

    public AuthController(IAuthService authService, IOptions<AuthOptions> authOptions)
    {
        _authService = authService ?? throw new ArgumentNullException(nameof(authService));
        _authOptions = authOptions?.Value ?? throw new ArgumentNullException(nameof(authOptions));
    }

    [AllowAnonymous]
    [HttpPost("register")]
    [ProducesResponseType(typeof(AuthSessionResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiValidationErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<AuthSessionResponse>> RegisterAsync(
        [FromBody] RegisterRequest? request,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return BadRequest(ApiValidationErrorResponse.Create(
                new Dictionary<string, string[]> { [string.Empty] = ["Request body is required."] },
                GetInstance(),
                GetTraceId()));
        }

        var result = await _authService.RegisterAsync(request, cancellationToken);
        return result.Status switch
        {
            AuthResultStatus.Created => CreatedWithSession(result),
            AuthResultStatus.Conflict => CreateProblemResult(
                ApiErrorResponse.ConflictError(
                    result.ErrorMessage ?? "An account with this email already exists.",
                    GetInstance(),
                    GetTraceId())),
            AuthResultStatus.ValidationError => BadRequest(ApiValidationErrorResponse.Create(
                result.ValidationErrors ?? new Dictionary<string, string[]>(),
                GetInstance(),
                GetTraceId())),
            _ => CreateProblemResult(
                ApiErrorResponse.InternalServerError(GetInstance(), GetTraceId()))
        };
    }

    [AllowAnonymous]
    [HttpPost("login")]
    [ProducesResponseType(typeof(AuthSessionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiValidationErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<AuthSessionResponse>> LoginAsync(
        [FromBody] LoginRequest? request,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return BadRequest(ApiValidationErrorResponse.Create(
                new Dictionary<string, string[]> { [string.Empty] = ["Request body is required."] },
                GetInstance(),
                GetTraceId()));
        }

        var result = await _authService.LoginAsync(request, cancellationToken);
        return result.Status switch
        {
            AuthResultStatus.Success => OkWithSession(result),
            AuthResultStatus.ValidationError => BadRequest(ApiValidationErrorResponse.Create(
                result.ValidationErrors ?? new Dictionary<string, string[]>(),
                GetInstance(),
                GetTraceId())),
            AuthResultStatus.Unauthorized => CreateProblemResult(
                ApiErrorResponse.Unauthorized(
                    result.ErrorMessage ?? "Invalid email or password.",
                    GetInstance(),
                    GetTraceId())),
            _ => CreateProblemResult(
                ApiErrorResponse.InternalServerError(GetInstance(), GetTraceId()))
        };
    }

    [AllowAnonymous]
    [HttpPost("refresh")]
    [ProducesResponseType(typeof(AuthSessionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<AuthSessionResponse>> RefreshAsync(CancellationToken cancellationToken)
    {
        var hasRefreshCookie = Request.Cookies.TryGetValue(AuthOptions.RefreshCookieName, out var refreshToken);
        if (hasRefreshCookie && !string.IsNullOrWhiteSpace(refreshToken) && !ValidateCsrfToken())
        {
            return CreateProblemResult(
                ApiErrorResponse.Forbidden(
                    "CSRF validation failed for refresh request.",
                    GetInstance(),
                    GetTraceId()));
        }

        var result = await _authService.RefreshAsync(refreshToken, cancellationToken);
        if (result.Status == AuthResultStatus.Success)
        {
            return OkWithSession(result);
        }

        ClearAuthCookies();
        return CreateProblemResult(
            ApiErrorResponse.Unauthorized(
                result.ErrorMessage ?? "Refresh session is invalid or expired.",
                GetInstance(),
                GetTraceId()));
    }

    [AllowAnonymous]
    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> LogoutAsync(CancellationToken cancellationToken)
    {
        var hasRefreshCookie = Request.Cookies.TryGetValue(AuthOptions.RefreshCookieName, out var refreshToken);
        if (hasRefreshCookie && !string.IsNullOrWhiteSpace(refreshToken) && !ValidateCsrfToken())
        {
            return CreateProblemResult(
                ApiErrorResponse.Forbidden(
                    "CSRF validation failed for logout request.",
                    GetInstance(),
                    GetTraceId()));
        }

        await _authService.LogoutAsync(refreshToken, cancellationToken);
        ClearAuthCookies();
        return NoContent();
    }

    [Authorize]
    [HttpGet("me")]
    [ProducesResponseType(typeof(AuthUserDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    public ActionResult<AuthUserDto> Me()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue(JwtRegisteredClaimNames.Sub);
        var email = User.FindFirstValue(ClaimTypes.Email)
            ?? User.FindFirstValue(JwtRegisteredClaimNames.Email);

        if (string.IsNullOrWhiteSpace(userId))
        {
            return CreateProblemResult(
                ApiErrorResponse.Unauthorized(
                    "Authenticated user identity is missing.",
                    GetInstance(),
                    GetTraceId()));
        }

        return Ok(new AuthUserDto(userId, email ?? string.Empty));
    }

    private ActionResult<AuthSessionResponse> CreatedWithSession(AuthServiceResult result)
    {
        SetAuthCookies(result);
        return Created(TodoApiRoutes.AuthMe, result.Session);
    }

    private ActionResult<AuthSessionResponse> OkWithSession(AuthServiceResult result)
    {
        SetAuthCookies(result);
        return Ok(result.Session);
    }

    private void SetAuthCookies(AuthServiceResult result)
    {
        if (Response is null || result.Session is null || string.IsNullOrEmpty(result.RefreshToken))
        {
            return;
        }

        var isSecure = (Request?.IsHttps ?? false) || _authOptions.UseSecureCookies;
        DateTimeOffset? persistentExpiry = result.Session.RememberMe && result.RefreshTokenExpiresAtUtc.HasValue
            ? new DateTimeOffset(DateTime.SpecifyKind(result.RefreshTokenExpiresAtUtc.Value, DateTimeKind.Utc))
            : null;

        var refreshCookieOptions = new CookieOptions
        {
            HttpOnly = true,
            Secure = isSecure,
            SameSite = SameSiteMode.Strict,
            Path = TodoApiRoutes.Auth,
            IsEssential = true,
            Expires = persistentExpiry
        };

        Response.Cookies.Append(AuthOptions.RefreshCookieName, result.RefreshToken, refreshCookieOptions);

        var csrfCookieOptions = new CookieOptions
        {
            HttpOnly = false,
            Secure = isSecure,
            SameSite = SameSiteMode.Strict,
            Path = "/",
            IsEssential = true,
            Expires = persistentExpiry
        };

        Response.Cookies.Append(AuthOptions.CsrfCookieName, GenerateCsrfToken(), csrfCookieOptions);
    }

    private void ClearAuthCookies()
    {
        if (Response is null)
        {
            return;
        }

        var isSecure = (Request?.IsHttps ?? false) || _authOptions.UseSecureCookies;
        Response.Cookies.Delete(AuthOptions.RefreshCookieName, new CookieOptions
        {
            HttpOnly = true,
            Secure = isSecure,
            SameSite = SameSiteMode.Strict,
            Path = TodoApiRoutes.Auth
        });

        Response.Cookies.Delete(AuthOptions.CsrfCookieName, new CookieOptions
        {
            HttpOnly = false,
            Secure = isSecure,
            SameSite = SameSiteMode.Strict,
            Path = "/"
        });
    }

    private bool ValidateCsrfToken()
    {
        if (Request is null)
        {
            return false;
        }

        if (!Request.Cookies.TryGetValue(AuthOptions.CsrfCookieName, out var csrfCookie) ||
            string.IsNullOrWhiteSpace(csrfCookie))
        {
            return false;
        }

        if (!Request.Headers.TryGetValue(AuthOptions.CsrfHeaderName, out var csrfHeaderValues))
        {
            return false;
        }

        var csrfHeader = csrfHeaderValues.ToString();
        if (string.IsNullOrWhiteSpace(csrfHeader))
        {
            return false;
        }

        var cookieBytes = Encoding.UTF8.GetBytes(csrfCookie);
        var headerBytes = Encoding.UTF8.GetBytes(csrfHeader);
        return cookieBytes.Length == headerBytes.Length &&
               CryptographicOperations.FixedTimeEquals(cookieBytes, headerBytes);
    }

    private static string GenerateCsrfToken()
    {
        return Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    private string? GetInstance() => Request?.Path.Value;

    private string? GetTraceId() => Activity.Current?.Id ?? HttpContext?.TraceIdentifier;

    private static ObjectResult CreateProblemResult(ApiErrorResponse error) =>
        new(error)
        {
            StatusCode = error.Status,
            ContentTypes = { ProblemJsonMediaType }
        };
}
