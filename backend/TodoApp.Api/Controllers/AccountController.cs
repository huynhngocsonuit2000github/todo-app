using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using TodoApp.Api.Configuration;
using TodoApp.Api.Contracts;
using TodoApp.Api.Services;

namespace TodoApp.Api.Controllers;

/// <summary>
/// Exposes authenticated personal profile and password-management endpoints (<c>/api/account/*</c>).
/// </summary>
[Authorize]
[ApiController]
[TodoValidationProblemFilter]
[Route(TodoApiRoutes.Account)]
public sealed class AccountController : ControllerBase
{
    private const string ProblemJsonMediaType = "application/problem+json";

    private readonly IAccountService _accountService;
    private readonly AuthOptions _authOptions;

    public AccountController(
        IAccountService accountService,
        IOptions<AuthOptions> authOptions)
    {
        _accountService = accountService ?? throw new ArgumentNullException(nameof(accountService));
        _authOptions = authOptions?.Value ?? throw new ArgumentNullException(nameof(authOptions));
    }

    [HttpGet("me")]
    [ProducesResponseType(typeof(AccountProfileDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AccountProfileDto>> GetMeAsync(CancellationToken cancellationToken)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _accountService.GetProfileAsync(userId, cancellationToken);
        return result.Status switch
        {
            AccountResultStatus.Success => Ok(result.Profile),
            AccountResultStatus.Unauthorized => CreateProblemResult(
                ApiErrorResponse.Unauthorized(
                    result.ErrorMessage ?? "Authentication is required.",
                    GetInstance(),
                    GetTraceId())),
            _ => CreateProblemResult(
                ApiErrorResponse.InternalServerError(GetInstance(), GetTraceId()))
        };
    }

    [HttpPut("profile")]
    [ProducesResponseType(typeof(AccountProfileDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiValidationErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AccountProfileDto>> UpdateProfileAsync(
        [FromBody] UpdateProfileRequest? request,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return BadRequest(ApiValidationErrorResponse.Create(
                new Dictionary<string, string[]> { [string.Empty] = ["Request body is required."] },
                GetInstance(),
                GetTraceId()));
        }

        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var result = await _accountService.UpdateProfileAsync(userId, request, cancellationToken);
        return result.Status switch
        {
            AccountResultStatus.Success => Ok(result.Profile),
            AccountResultStatus.ValidationError => BadRequest(ApiValidationErrorResponse.Create(
                result.ValidationErrors ?? new Dictionary<string, string[]>(),
                GetInstance(),
                GetTraceId())),
            AccountResultStatus.Conflict => CreateProblemResult(
                ApiErrorResponse.ConflictError(
                    result.ErrorMessage ?? "An account with this email already exists.",
                    GetInstance(),
                    GetTraceId())),
            AccountResultStatus.Unauthorized => CreateProblemResult(
                ApiErrorResponse.Unauthorized(
                    result.ErrorMessage ?? "Authentication is required.",
                    GetInstance(),
                    GetTraceId())),
            _ => CreateProblemResult(
                ApiErrorResponse.InternalServerError(GetInstance(), GetTraceId()))
        };
    }

    [HttpPost("change-password")]
    [EnableRateLimiting(AuthOptions.AuthRateLimitPolicyName)]
    [ProducesResponseType(typeof(ChangePasswordResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiValidationErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<ChangePasswordResponse>> ChangePasswordAsync(
        [FromBody] ChangePasswordRequest? request,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return BadRequest(ApiValidationErrorResponse.Create(
                new Dictionary<string, string[]> { [string.Empty] = ["Request body is required."] },
                GetInstance(),
                GetTraceId()));
        }

        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        Request.Cookies.TryGetValue(AuthOptions.RefreshCookieName, out var currentRefreshToken);

        var result = await _accountService.ChangePasswordAsync(
            userId,
            request,
            currentRefreshToken,
            cancellationToken);

        if (result.Status == AccountResultStatus.Success && result.SessionResult is not null)
        {
            AuthCookieHelper.SetAuthCookies(Request, Response, _authOptions, result.SessionResult);
            return Ok(result.Response);
        }

        return result.Status switch
        {
            AccountResultStatus.ValidationError => BadRequest(ApiValidationErrorResponse.Create(
                result.ValidationErrors ?? new Dictionary<string, string[]>(),
                GetInstance(),
                GetTraceId())),
            AccountResultStatus.Unauthorized => CreateProblemResult(
                ApiErrorResponse.Unauthorized(
                    result.ErrorMessage ?? "Authentication is required.",
                    GetInstance(),
                    GetTraceId())),
            _ => CreateProblemResult(
                ApiErrorResponse.InternalServerError(GetInstance(), GetTraceId()))
        };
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
