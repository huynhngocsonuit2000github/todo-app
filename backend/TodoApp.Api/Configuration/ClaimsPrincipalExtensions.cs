using System.Diagnostics;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using TodoApp.Api.Contracts;

namespace TodoApp.Api.Configuration;

/// <summary>
/// Helpers for deriving the authenticated user's identity from validated claims.
/// </summary>
public static class ClaimsPrincipalExtensions
{
    public static string? GetUserId(this ClaimsPrincipal? principal)
    {
        if (principal?.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? principal.FindFirstValue(JwtRegisteredClaimNames.Sub);

        return string.IsNullOrWhiteSpace(userId) ? null : userId;
    }

    public static bool TryGetAuthenticatedUserId(
        this ControllerBase controller,
        out string userId,
        out ObjectResult unauthorizedResult)
    {
        ArgumentNullException.ThrowIfNull(controller);

        var resolved = controller.User.GetUserId();
        if (resolved is not null)
        {
            userId = resolved;
            unauthorizedResult = null!;
            return true;
        }

        var error = ApiErrorResponse.Unauthorized(
            "Authenticated user identity is missing.",
            controller.Request?.Path.Value,
            Activity.Current?.Id ?? controller.HttpContext?.TraceIdentifier);

        userId = string.Empty;
        unauthorizedResult = new ObjectResult(error)
        {
            StatusCode = error.Status,
            ContentTypes = { "application/problem+json" }
        };
        return false;
    }
}
