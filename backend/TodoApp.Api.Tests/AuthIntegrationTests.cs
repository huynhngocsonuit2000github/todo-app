using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Net.Http.Headers;
using TodoApp.Api.Configuration;
using TodoApp.Api.Contracts;
using TodoApp.Api.Persistence;
using Xunit;

namespace TodoApp.Api.Tests;

/// <summary>
/// End-to-end integration tests covering registration, login, duplicate/invalid credentials,
/// JWT expiration, refresh token rotation and reuse revocation, Remember Me bounds, logout,
/// CSRF safeguards, and auth endpoint rate limiting.
/// </summary>
public sealed class AuthIntegrationTests : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = TodoJsonOptions.CreateDefault();
    private readonly string _tempDirectory;

    public AuthIntegrationTests()
    {
        _tempDirectory = Path.Combine(
            Path.GetTempPath(),
            $"todoapp-auth-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDirectory);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_tempDirectory))
        {
            try
            {
                Directory.Delete(_tempDirectory, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    [Fact]
    public async Task Register_ValidUser_ReturnsCreatedWithHashedTokensAndAllowsProtectedAccess()
    {
        var clock = new MutableTimeProvider(new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero));
        using var factory = CreateFactory("register-valid.db", clock);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

        using var response = await client.PostAsJsonAsync(
            TodoApiRoutes.AuthRegister,
            new RegisterRequest
            {
                Email = "  Alice@Example.com ",
                Password = "Password123!",
                RememberMe = true
            },
            JsonOptions);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var session = await response.Content.ReadFromJsonAsync<AuthSessionResponse>(JsonOptions);
        Assert.NotNull(session);
        Assert.Equal("Bearer", session.TokenType);
        Assert.False(string.IsNullOrWhiteSpace(session.AccessToken));
        Assert.True(session.RememberMe);
        Assert.Equal("alice@example.com", session.User.Email);

        var cookies = ParseSetCookies(response);
        Assert.True(cookies.TryGetValue(AuthOptions.RefreshCookieName, out var refreshCookie));
        Assert.True(refreshCookie.HttpOnly);
        Assert.Equal(TodoApiRoutes.Auth, refreshCookie.Path.Value);
        Assert.NotNull(refreshCookie.Expires);

        Assert.True(cookies.TryGetValue(AuthOptions.CsrfCookieName, out var csrfCookie));
        Assert.False(csrfCookie.HttpOnly);
        Assert.False(string.IsNullOrWhiteSpace(csrfCookie.Value.Value));

        // Verify password and refresh token are not stored in plaintext in SQLite
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TodoDbContext>();
            var user = await db.Users.AsNoTracking().SingleAsync(u => u.Email == "alice@example.com");
            Assert.NotEqual("Password123!", user.PasswordHash);

            var persistedToken = await db.RefreshTokens.AsNoTracking().SingleAsync(t => t.UserId == user.Id);
            Assert.NotEqual(refreshCookie.Value.Value, persistedToken.TokenHash);
            Assert.True(persistedToken.IsPersistent);
            Assert.Null(persistedToken.RevokedAtUtc);
        }

        // Verify JWT grants access to protected endpoints
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        using var meResponse = await client.GetAsync(TodoApiRoutes.AuthMe);
        Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);
        var me = await meResponse.Content.ReadFromJsonAsync<AuthUserDto>(JsonOptions);
        Assert.Equal("alice@example.com", me?.Email);

        using var todosResponse = await client.GetAsync(TodoApiRoutes.Todos);
        Assert.Equal(HttpStatusCode.OK, todosResponse.StatusCode);
    }

    [Fact]
    public async Task Register_DuplicateAccount_Returns409Conflict()
    {
        using var factory = CreateFactory("register-dup.db");
        using var client = factory.CreateClient();

        using var first = await client.PostAsJsonAsync(
            TodoApiRoutes.AuthRegister,
            new RegisterRequest { Email = "bob@example.com", Password = "Password123!" },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        using var duplicate = await client.PostAsJsonAsync(
            TodoApiRoutes.AuthRegister,
            new RegisterRequest { Email = "BOB@example.com", Password = "Password123!" },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        var error = await duplicate.Content.ReadFromJsonAsync<ApiErrorResponse>(JsonOptions);
        Assert.NotNull(error);
        Assert.Equal(ApiErrorCodes.Conflict, error.ErrorCode);
    }

    [Theory]
    [InlineData("not-an-email", "Password123!")]
    [InlineData("user@example.com", "short")]
    [InlineData("user@example.com", "alllowercase1")]
    [InlineData("user@example.com", "ALLUPPERCASE1")]
    [InlineData("user@example.com", "NoDigitsHere")]
    public async Task Register_InvalidInput_Returns400ValidationError(string email, string password)
    {
        using var factory = CreateFactory($"register-invalid-{Guid.NewGuid():N}.db");
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync(
            TodoApiRoutes.AuthRegister,
            new RegisterRequest { Email = email, Password = password },
            JsonOptions);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ApiValidationErrorResponse>(JsonOptions);
        Assert.NotNull(error);
        Assert.Equal(ApiErrorCodes.ValidationError, error.ErrorCode);
    }

    [Fact]
    public async Task Login_WithInvalidCredentials_ReturnsUniform401WithoutLeakingTokens()
    {
        using var factory = CreateFactory("login-invalid.db");
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

        using var reg = await client.PostAsJsonAsync(
            TodoApiRoutes.AuthRegister,
            new RegisterRequest { Email = "user@example.com", Password = "Password123!" },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, reg.StatusCode);

        using var wrongPassword = await client.PostAsJsonAsync(
            TodoApiRoutes.AuthLogin,
            new LoginRequest { Email = "user@example.com", Password = "WrongPassword123!" },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        var wrongPwdErr = await wrongPassword.Content.ReadFromJsonAsync<ApiErrorResponse>(JsonOptions);

        using var unknownEmail = await client.PostAsJsonAsync(
            TodoApiRoutes.AuthLogin,
            new LoginRequest { Email = "missing@example.com", Password = "Password123!" },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmail.StatusCode);
        var unknownErr = await unknownEmail.Content.ReadFromJsonAsync<ApiErrorResponse>(JsonOptions);

        Assert.Equal(ApiErrorCodes.Unauthorized, wrongPwdErr?.ErrorCode);
        Assert.Equal(ApiErrorCodes.Unauthorized, unknownErr?.ErrorCode);
        Assert.Equal(wrongPwdErr?.Detail, unknownErr?.Detail);
        Assert.False(wrongPassword.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task ProtectedEndpoints_RejectAnonymousInvalidAndExpiredTokensWith401()
    {
        var clock = new MutableTimeProvider(new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero));
        using var factory = CreateFactory("protected-expiry.db", clock);
        using var client = factory.CreateClient();

        // 1. Unauthenticated request rejected
        using var anonTodos = await client.GetAsync(TodoApiRoutes.Todos);
        Assert.Equal(HttpStatusCode.Unauthorized, anonTodos.StatusCode);
        var anonErr = await anonTodos.Content.ReadFromJsonAsync<ApiErrorResponse>(JsonOptions);
        Assert.Equal(ApiErrorCodes.Unauthorized, anonErr?.ErrorCode);

        // 2. Malformed token rejected
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "not.a.jwt");
        using var badJwt = await client.GetAsync(TodoApiRoutes.Todos);
        Assert.Equal(HttpStatusCode.Unauthorized, badJwt.StatusCode);

        // 3. Valid token succeeds, then fails immediately after AccessTokenMinutes (15m) elapses
        using var reg = await client.PostAsJsonAsync(
            TodoApiRoutes.AuthRegister,
            new RegisterRequest { Email = "expiry@example.com", Password = "Password123!" },
            JsonOptions);
        var session = await reg.Content.ReadFromJsonAsync<AuthSessionResponse>(JsonOptions);
        Assert.NotNull(session);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        using var validRes = await client.GetAsync(TodoApiRoutes.Todos);
        Assert.Equal(HttpStatusCode.OK, validRes.StatusCode);

        clock.Advance(TimeSpan.FromMinutes(15));
        using var expiredRes = await client.GetAsync(TodoApiRoutes.Todos);
        Assert.Equal(HttpStatusCode.Unauthorized, expiredRes.StatusCode);
    }

    [Fact]
    public async Task Refresh_RotatesTokens_EnforcesCsrf_AndRevokesFamilyOnReuse()
    {
        var clock = new MutableTimeProvider(new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero));
        using var factory = CreateFactory("refresh-rotation.db", clock);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

        using var loginResponse = await client.PostAsJsonAsync(
            TodoApiRoutes.AuthRegister,
            new RegisterRequest
            {
                Email = "rotate@example.com",
                Password = "Password123!",
                RememberMe = true
            },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, loginResponse.StatusCode);

        var initialCookies = ParseSetCookies(loginResponse);
        var initialRefresh = initialCookies[AuthOptions.RefreshCookieName].Value.Value!;
        var initialCsrf = initialCookies[AuthOptions.CsrfCookieName].Value.Value!;

        // Missing CSRF header -> 403 Forbidden
        using (var noCsrfRequest = CreateCookieRequest(TodoApiRoutes.AuthRefresh, initialRefresh, initialCsrf, includeCsrfHeader: false))
        using (var noCsrfResponse = await client.SendAsync(noCsrfRequest))
        {
            Assert.Equal(HttpStatusCode.Forbidden, noCsrfResponse.StatusCode);
            var err = await noCsrfResponse.Content.ReadFromJsonAsync<ApiErrorResponse>(JsonOptions);
            Assert.Equal(ApiErrorCodes.Forbidden, err?.ErrorCode);
        }

        // Valid refresh rotates token
        clock.Advance(TimeSpan.FromMinutes(20));
        string rotatedRefresh;
        string rotatedCsrf;
        using (var refreshRequest = CreateCookieRequest(TodoApiRoutes.AuthRefresh, initialRefresh, initialCsrf))
        using (var refreshResponse = await client.SendAsync(refreshRequest))
        {
            Assert.Equal(HttpStatusCode.OK, refreshResponse.StatusCode);
            var rotatedSession = await refreshResponse.Content.ReadFromJsonAsync<AuthSessionResponse>(JsonOptions);
            Assert.NotNull(rotatedSession);
            Assert.False(string.IsNullOrWhiteSpace(rotatedSession.AccessToken));

            var rotatedCookies = ParseSetCookies(refreshResponse);
            rotatedRefresh = rotatedCookies[AuthOptions.RefreshCookieName].Value.Value!;
            rotatedCsrf = rotatedCookies[AuthOptions.CsrfCookieName].Value.Value!;
            Assert.NotEqual(initialRefresh, rotatedRefresh);
        }

        // Reusing the old (already rotated) refresh token triggers reuse detection and revokes family
        using (var reuseRequest = CreateCookieRequest(TodoApiRoutes.AuthRefresh, initialRefresh, initialCsrf))
        using (var reuseResponse = await client.SendAsync(reuseRequest))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, reuseResponse.StatusCode);
        }

        // Even the newly rotated token is now revoked because the token family was compromised
        using (var afterReuseRequest = CreateCookieRequest(TodoApiRoutes.AuthRefresh, rotatedRefresh, rotatedCsrf))
        using (var afterReuseResponse = await client.SendAsync(afterReuseRequest))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, afterReuseResponse.StatusCode);
        }
    }

    [Fact]
    public async Task RememberMe_VersusSessionOnly_EnforcesBoundedLifetimesAndCookiePersistence()
    {
        var clock = new MutableTimeProvider(new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero));
        using var factory = CreateFactory("remember-me.db", clock);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

        // Session-only registration (rememberMe = false): no Expires on cookie, bounded at 12h
        using var sessionReg = await client.PostAsJsonAsync(
            TodoApiRoutes.AuthRegister,
            new RegisterRequest { Email = "session@example.com", Password = "Password123!", RememberMe = false },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, sessionReg.StatusCode);
        var sessionCookies = ParseSetCookies(sessionReg);
        Assert.Null(sessionCookies[AuthOptions.RefreshCookieName].Expires);

        var sessionPayload = await sessionReg.Content.ReadFromJsonAsync<AuthSessionResponse>(JsonOptions);
        Assert.False(sessionPayload!.RememberMe);

        // Persistent registration (rememberMe = true): has Expires on cookie, bounded at 14d
        using var persistentReg = await client.PostAsJsonAsync(
            TodoApiRoutes.AuthRegister,
            new RegisterRequest { Email = "persistent@example.com", Password = "Password123!", RememberMe = true },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, persistentReg.StatusCode);
        var persistentCookies = ParseSetCookies(persistentReg);
        Assert.NotNull(persistentCookies[AuthOptions.RefreshCookieName].Expires);

        var persistentRefresh = persistentCookies[AuthOptions.RefreshCookieName].Value.Value!;
        var persistentCsrf = persistentCookies[AuthOptions.CsrfCookieName].Value.Value!;

        // Advance 13 hours: session-only expires, persistent still refreshes
        clock.Advance(TimeSpan.FromHours(13));

        using (var expiredSessionReq = CreateCookieRequest(
                   TodoApiRoutes.AuthRefresh,
                   sessionCookies[AuthOptions.RefreshCookieName].Value.Value!,
                   sessionCookies[AuthOptions.CsrfCookieName].Value.Value!))
        using (var expiredSessionRes = await client.SendAsync(expiredSessionReq))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, expiredSessionRes.StatusCode);
        }

        using (var validPersistentReq = CreateCookieRequest(TodoApiRoutes.AuthRefresh, persistentRefresh, persistentCsrf))
        using (var validPersistentRes = await client.SendAsync(validPersistentReq))
        {
            Assert.Equal(HttpStatusCode.OK, validPersistentRes.StatusCode);
            var refreshedCookies = ParseSetCookies(validPersistentRes);
            persistentRefresh = refreshedCookies[AuthOptions.RefreshCookieName].Value.Value!;
            persistentCsrf = refreshedCookies[AuthOptions.CsrfCookieName].Value.Value!;
        }

        // Advance past RememberMeDays (14 days total): bounded persistent session expires
        clock.Advance(TimeSpan.FromDays(14));
        using (var expiredPersistentReq = CreateCookieRequest(TodoApiRoutes.AuthRefresh, persistentRefresh, persistentCsrf))
        using (var expiredPersistentRes = await client.SendAsync(expiredPersistentReq))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, expiredPersistentRes.StatusCode);
        }
    }

    [Fact]
    public async Task Logout_RevokesRefreshSessionAndClearsCookies()
    {
        using var factory = CreateFactory("logout.db");
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

        using var reg = await client.PostAsJsonAsync(
            TodoApiRoutes.AuthRegister,
            new RegisterRequest { Email = "logout@example.com", Password = "Password123!", RememberMe = true },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, reg.StatusCode);

        var cookies = ParseSetCookies(reg);
        var refreshToken = cookies[AuthOptions.RefreshCookieName].Value.Value!;
        var csrfToken = cookies[AuthOptions.CsrfCookieName].Value.Value!;

        using (var logoutReq = CreateCookieRequest(TodoApiRoutes.AuthLogout, refreshToken, csrfToken))
        using (var logoutRes = await client.SendAsync(logoutReq))
        {
            Assert.Equal(HttpStatusCode.NoContent, logoutRes.StatusCode);
            var cleared = ParseSetCookies(logoutRes);
            Assert.Equal(string.Empty, cleared[AuthOptions.RefreshCookieName].Value.Value);
            Assert.Equal(string.Empty, cleared[AuthOptions.CsrfCookieName].Value.Value);
        }

        using (var refreshAfterLogoutReq = CreateCookieRequest(TodoApiRoutes.AuthRefresh, refreshToken, csrfToken))
        using (var refreshAfterLogoutRes = await client.SendAsync(refreshAfterLogoutReq))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, refreshAfterLogoutRes.StatusCode);
        }
    }

    [Fact]
    public async Task AuthEndpoints_EnforceRateLimitingWith429AndRetryAfter()
    {
        using var factory = CreateFactory("rate-limit.db", rateLimitPermitCount: 3);
        using var client = factory.CreateClient();

        for (var i = 0; i < 3; i++)
        {
            using var attempt = await client.PostAsJsonAsync(
                TodoApiRoutes.AuthLogin,
                new LoginRequest { Email = "nobody@example.com", Password = "Password123!" },
                JsonOptions);
            Assert.Equal(HttpStatusCode.Unauthorized, attempt.StatusCode);
        }

        using var limited = await client.PostAsJsonAsync(
            TodoApiRoutes.AuthLogin,
            new LoginRequest { Email = "nobody@example.com", Password = "Password123!" },
            JsonOptions);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal("application/problem+json", limited.Content.Headers.ContentType?.MediaType);
        Assert.True(limited.Headers.Contains("Retry-After"));

        var error = await limited.Content.ReadFromJsonAsync<ApiErrorResponse>(JsonOptions);
        Assert.Equal(ApiErrorCodes.RateLimitExceeded, error?.ErrorCode);
    }

    private AuthApiFactory CreateFactory(
        string databaseFileName,
        TimeProvider? timeProvider = null,
        int rateLimitPermitCount = 50)
    {
        var dbPath = Path.Combine(_tempDirectory, databaseFileName);
        return new AuthApiFactory($"Data Source={dbPath}", timeProvider, rateLimitPermitCount);
    }

    private static HttpRequestMessage CreateCookieRequest(
        string url,
        string refreshToken,
        string csrfToken,
        bool includeCsrfHeader = true)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Add(
            "Cookie",
            $"{AuthOptions.RefreshCookieName}={refreshToken}; {AuthOptions.CsrfCookieName}={csrfToken}");

        if (includeCsrfHeader)
        {
            request.Headers.Add(AuthOptions.CsrfHeaderName, csrfToken);
        }

        return request;
    }

    private static Dictionary<string, SetCookieHeaderValue> ParseSetCookies(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("Set-Cookie", out var rawCookies))
        {
            return new Dictionary<string, SetCookieHeaderValue>(StringComparer.Ordinal);
        }

        return SetCookieHeaderValue.ParseList(rawCookies.ToList())
            .Where(c => c.Name.HasValue)
            .ToDictionary(c => c.Name.Value!, c => c, StringComparer.Ordinal);
    }

    private sealed class MutableTimeProvider : TimeProvider
    {
        private DateTimeOffset _utcNow;

        public MutableTimeProvider(DateTimeOffset initialUtcNow)
        {
            _utcNow = initialUtcNow;
        }

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);
    }

    private sealed class AuthApiFactory : WebApplicationFactory<Program>
    {
        private readonly string _connectionString;
        private readonly TimeProvider? _timeProvider;
        private readonly int _rateLimitPermitCount;

        public AuthApiFactory(
            string connectionString,
            TimeProvider? timeProvider = null,
            int rateLimitPermitCount = 50)
        {
            _connectionString = connectionString;
            _timeProvider = timeProvider;
            _rateLimitPermitCount = rateLimitPermitCount;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = _connectionString,
                    ["Persistence:AutoMigrate"] = "true",
                    ["Auth:RateLimitPermitCount"] = _rateLimitPermitCount.ToString(),
                    ["Auth:RateLimitWindowSeconds"] = "60"
                });
            });

            if (_timeProvider is not null)
            {
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<TimeProvider>();
                    services.AddSingleton(_timeProvider);
                });
            }
        }
    }
}
