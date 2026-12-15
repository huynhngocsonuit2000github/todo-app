using System.Security.Cryptography;
using TodoApp.Api.Configuration;
using TodoApp.Api.Contracts;
using TodoApp.Api.Services;

namespace TodoApp.Api.Controllers;

/// <summary>
/// Shared helper for setting and clearing refresh and CSRF cookies across auth/account endpoints.
/// </summary>
internal static class AuthCookieHelper
{
    public static void SetAuthCookies(
        HttpRequest? request,
        HttpResponse? response,
        AuthOptions authOptions,
        AuthServiceResult result)
    {
        if (response is null || result.Session is null || string.IsNullOrEmpty(result.RefreshToken))
        {
            return;
        }

        var isSecure = (request?.IsHttps ?? false) || authOptions.UseSecureCookies;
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

        response.Cookies.Append(AuthOptions.RefreshCookieName, result.RefreshToken, refreshCookieOptions);

        var csrfCookieOptions = new CookieOptions
        {
            HttpOnly = false,
            Secure = isSecure,
            SameSite = SameSiteMode.Strict,
            Path = "/",
            IsEssential = true,
            Expires = persistentExpiry
        };

        response.Cookies.Append(AuthOptions.CsrfCookieName, GenerateCsrfToken(), csrfCookieOptions);
    }

    public static void ClearAuthCookies(
        HttpRequest? request,
        HttpResponse? response,
        AuthOptions authOptions)
    {
        if (response is null)
        {
            return;
        }

        var isSecure = (request?.IsHttps ?? false) || authOptions.UseSecureCookies;
        response.Cookies.Delete(AuthOptions.RefreshCookieName, new CookieOptions
        {
            HttpOnly = true,
            Secure = isSecure,
            SameSite = SameSiteMode.Strict,
            Path = TodoApiRoutes.Auth
        });

        response.Cookies.Delete(AuthOptions.CsrfCookieName, new CookieOptions
        {
            HttpOnly = false,
            Secure = isSecure,
            SameSite = SameSiteMode.Strict,
            Path = "/"
        });
    }

    private static string GenerateCsrfToken()
    {
        return Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }
}
