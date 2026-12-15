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
using Microsoft.Net.Http.Headers;
using TodoApp.Api.Configuration;
using TodoApp.Api.Contracts;
using TodoApp.Api.Persistence;
using Xunit;

namespace TodoApp.Api.Tests;

/// <summary>
/// End-to-end integration tests for <c>/api/account/*</c> profile retrieval, profile validation/update,
/// cross-account isolation, password change validation, old-password rejection, and prior session revocation.
/// </summary>
public sealed class AccountIntegrationTests : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = TodoJsonOptions.CreateDefault();
    private readonly string _tempDirectory;

    public AccountIntegrationTests()
    {
        _tempDirectory = Path.Combine(
            Path.GetTempPath(),
            $"todoapp-account-tests-{Guid.NewGuid():N}");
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
    public async Task AccountEndpoints_RejectAnonymousRequestsWith401WithoutLeakingData()
    {
        using var factory = CreateFactory("account-anon.db");
        using var client = factory.CreateClient();

        using var meResponse = await client.GetAsync(TodoApiRoutes.AccountMe);
        Assert.Equal(HttpStatusCode.Unauthorized, meResponse.StatusCode);
        var meError = await meResponse.Content.ReadFromJsonAsync<ApiErrorResponse>(JsonOptions);
        Assert.Equal(ApiErrorCodes.Unauthorized, meError?.ErrorCode);

        using var profileResponse = await client.PutAsJsonAsync(
            TodoApiRoutes.AccountProfile,
            new UpdateProfileRequest { DisplayName = "Hacker" },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Unauthorized, profileResponse.StatusCode);

        using var passwordResponse = await client.PostAsJsonAsync(
            TodoApiRoutes.AccountChangePassword,
            new ChangePasswordRequest
            {
                CurrentPassword = "Password123!",
                NewPassword = "NewPassword123!"
            },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Unauthorized, passwordResponse.StatusCode);
    }

    [Fact]
    public async Task GetMeAndUpdateProfile_OperatesStrictlyOnAuthenticatedUsersOwnAccount()
    {
        using var factory = CreateFactory("account-profile-isolation.db");
        using var aliceClient = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        using var bobClient = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

        var aliceSession = await RegisterAsync(aliceClient, "alice@example.com", "Password123!");
        var bobSession = await RegisterAsync(bobClient, "bob@example.com", "Password123!");

        aliceClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", aliceSession.AccessToken);
        bobClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", bobSession.AccessToken);

        // Initial GET /api/account/me returns Alice's own profile
        using var aliceMeRes = await aliceClient.GetAsync(TodoApiRoutes.AccountMe);
        Assert.Equal(HttpStatusCode.OK, aliceMeRes.StatusCode);
        var aliceMe = await aliceMeRes.Content.ReadFromJsonAsync<AccountProfileDto>(JsonOptions);
        Assert.NotNull(aliceMe);
        Assert.Equal(aliceSession.User.Id, aliceMe.Id);
        Assert.Equal("alice@example.com", aliceMe.Email);
        Assert.Equal(string.Empty, aliceMe.DisplayName);
        Assert.Null(aliceMe.PhoneNumber);
        Assert.Equal(1, aliceMe.ActiveSessionCount);

        // Alice updates her profile (including trimmed values)
        using var updateRes = await aliceClient.PutAsJsonAsync(
            TodoApiRoutes.AccountProfile,
            new UpdateProfileRequest
            {
                DisplayName = "  Alice Johnson  ",
                Email = "  Alice.New@Example.com  ",
                PhoneNumber = "  +1 (555) 123-4567  "
            },
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, updateRes.StatusCode);
        var updatedAlice = await updateRes.Content.ReadFromJsonAsync<AccountProfileDto>(JsonOptions);
        Assert.NotNull(updatedAlice);
        Assert.Equal(aliceSession.User.Id, updatedAlice.Id);
        Assert.Equal("Alice Johnson", updatedAlice.DisplayName);
        Assert.Equal("alice.new@example.com", updatedAlice.Email);
        Assert.Equal("+1 (555) 123-4567", updatedAlice.PhoneNumber);

        // Existing Bearer token remains valid after profile update and GET /api/account/me reflects changes
        using var aliceAfterUpdateRes = await aliceClient.GetAsync(TodoApiRoutes.AccountMe);
        Assert.Equal(HttpStatusCode.OK, aliceAfterUpdateRes.StatusCode);
        var aliceAfterUpdate = await aliceAfterUpdateRes.Content.ReadFromJsonAsync<AccountProfileDto>(JsonOptions);
        Assert.Equal("Alice Johnson", aliceAfterUpdate?.DisplayName);
        Assert.Equal("alice.new@example.com", aliceAfterUpdate?.Email);

        // Bob's profile remains completely untouched
        using var bobMeRes = await bobClient.GetAsync(TodoApiRoutes.AccountMe);
        Assert.Equal(HttpStatusCode.OK, bobMeRes.StatusCode);
        var bobMe = await bobMeRes.Content.ReadFromJsonAsync<AccountProfileDto>(JsonOptions);
        Assert.NotNull(bobMe);
        Assert.Equal(bobSession.User.Id, bobMe.Id);
        Assert.Equal("bob@example.com", bobMe.Email);
        Assert.Equal(string.Empty, bobMe.DisplayName);

        // Alice cannot hijack Bob's email -> 409 Conflict without leaking Bob's data
        using var conflictRes = await aliceClient.PutAsJsonAsync(
            TodoApiRoutes.AccountProfile,
            new UpdateProfileRequest { Email = "BOB@example.com" },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, conflictRes.StatusCode);
        var conflictError = await conflictRes.Content.ReadFromJsonAsync<ApiErrorResponse>(JsonOptions);
        Assert.Equal(ApiErrorCodes.Conflict, conflictError?.ErrorCode);
        Assert.DoesNotContain(bobSession.User.Id, conflictError?.Detail ?? string.Empty);

        // Alice can log in with her new email
        using var loginNewEmailRes = await aliceClient.PostAsJsonAsync(
            TodoApiRoutes.AuthLogin,
            new LoginRequest { Email = "alice.new@example.com", Password = "Password123!" },
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, loginNewEmailRes.StatusCode);
    }

    [Fact]
    public async Task UpdateProfile_ClearingPhoneNumberWithEmptyString_PersistsNull()
    {
        using var factory = CreateFactory($"account-clear-phone-{Guid.NewGuid():N}.db");
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(factory);

        using var setPhoneRes = await client.PutAsJsonAsync(
            TodoApiRoutes.AccountProfile,
            new UpdateProfileRequest
            {
                DisplayName = "Alice",
                PhoneNumber = "+15551234567"
            },
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, setPhoneRes.StatusCode);
        var withPhone = await setPhoneRes.Content.ReadFromJsonAsync<AccountProfileDto>(JsonOptions);
        Assert.Equal("+15551234567", withPhone?.PhoneNumber);

        using var clearPhoneRes = await client.PutAsJsonAsync(
            TodoApiRoutes.AccountProfile,
            new UpdateProfileRequest
            {
                DisplayName = "Alice",
                PhoneNumber = ""
            },
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, clearPhoneRes.StatusCode);
        var cleared = await clearPhoneRes.Content.ReadFromJsonAsync<AccountProfileDto>(JsonOptions);
        Assert.NotNull(cleared);
        Assert.Null(cleared.PhoneNumber);

        using var meRes = await client.GetAsync(TodoApiRoutes.AccountMe);
        Assert.Equal(HttpStatusCode.OK, meRes.StatusCode);
        var me = await meRes.Content.ReadFromJsonAsync<AccountProfileDto>(JsonOptions);
        Assert.NotNull(me);
        Assert.Null(me.PhoneNumber);
    }

    [Theory]
    [InlineData("too-long-name", "valid@example.com", "+15551234567", "displayName")]
    [InlineData("Alice", "not-an-email", "+15551234567", "email")]
    [InlineData("Alice", "   ", "+15551234567", "email")]
    [InlineData("Alice", "valid@example.com", "abc-invalid", "phoneNumber")]
    public async Task UpdateProfile_InvalidInputs_Returns400ValidationError(
        string displayNameKey,
        string email,
        string phoneNumber,
        string expectedErrorField)
    {
        using var factory = CreateFactory($"account-profile-val-{Guid.NewGuid():N}.db");
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(factory);

        var displayName = displayNameKey == "too-long-name"
            ? new string('A', TodoContractConstants.DisplayNameMaxLength + 1)
            : displayNameKey;

        using var response = await client.PutAsJsonAsync(
            TodoApiRoutes.AccountProfile,
            new UpdateProfileRequest
            {
                DisplayName = displayName,
                Email = email,
                PhoneNumber = phoneNumber
            },
            JsonOptions);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var validationError = await response.Content.ReadFromJsonAsync<ApiValidationErrorResponse>(JsonOptions);
        Assert.NotNull(validationError);
        Assert.Equal(ApiErrorCodes.ValidationError, validationError.ErrorCode);
        Assert.True(
            validationError.Errors.ContainsKey(expectedErrorField),
            $"Expected validation error for '{expectedErrorField}', got: {string.Join(", ", validationError.Errors.Keys)}");
    }

    [Fact]
    public async Task ChangePassword_WithIncorrectCurrentPassword_Returns400AndKeepsPasswordAndSessionsValid()
    {
        using var factory = CreateFactory("account-wrong-current-pwd.db");
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

        var session = await RegisterAsync(client, "carol@example.com", "Password123!");
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", session.AccessToken);

        using var response = await client.PostAsJsonAsync(
            TodoApiRoutes.AccountChangePassword,
            new ChangePasswordRequest
            {
                CurrentPassword = "WrongPassword123!",
                NewPassword = "NewPassword456!"
            },
            JsonOptions);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ApiValidationErrorResponse>(JsonOptions);
        Assert.NotNull(error);
        Assert.Equal(ApiErrorCodes.ValidationError, error.ErrorCode);
        Assert.True(error.Errors.ContainsKey("currentPassword"));

        // Original access token still works and original password still logs in
        using var meRes = await client.GetAsync(TodoApiRoutes.AccountMe);
        Assert.Equal(HttpStatusCode.OK, meRes.StatusCode);

        using var loginOldRes = await client.PostAsJsonAsync(
            TodoApiRoutes.AuthLogin,
            new LoginRequest { Email = "carol@example.com", Password = "Password123!" },
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, loginOldRes.StatusCode);
    }

    [Theory]
    [InlineData("Password123!", "short")]
    [InlineData("Password123!", "alllowercase1")]
    [InlineData("Password123!", "ALLUPPERCASE1")]
    [InlineData("Password123!", "NoDigitsHere")]
    [InlineData("Password123!", "Password123!")]
    public async Task ChangePassword_WithWeakOrIdenticalNewPassword_Returns400ValidationError(
        string currentPassword,
        string newPassword)
    {
        using var factory = CreateFactory($"account-weak-pwd-{Guid.NewGuid():N}.db");
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(factory);

        using var response = await client.PostAsJsonAsync(
            TodoApiRoutes.AccountChangePassword,
            new ChangePasswordRequest
            {
                CurrentPassword = currentPassword,
                NewPassword = newPassword
            },
            JsonOptions);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ApiValidationErrorResponse>(JsonOptions);
        Assert.NotNull(error);
        Assert.Equal(ApiErrorCodes.ValidationError, error.ErrorCode);
        Assert.True(error.Errors.ContainsKey("newPassword"));
    }

    [Fact]
    public async Task ChangePassword_ValidCredentials_RevokesAllPriorSessionsAndRejectsOldPassword()
    {
        using var factory = CreateFactory("account-change-pwd-revoke.db");
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

        // Create two active sessions for Alice (e.g., two devices) and one session for Bob
        var (aliceSession1, aliceRefresh1, aliceCsrf1) =
            await RegisterWithCookiesAsync(client, "alice@example.com", "Password123!", rememberMe: true);
        var (aliceSession2, aliceRefresh2, aliceCsrf2) =
            await LoginWithCookiesAsync(client, "alice@example.com", "Password123!", rememberMe: false);
        var (bobSession, bobRefresh, bobCsrf) =
            await RegisterWithCookiesAsync(client, "bob@example.com", "BobPassword123!", rememberMe: true);

        // Alice verifies both sessions exist before password change
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", aliceSession2.AccessToken);
        using (var preMe = await client.GetAsync(TodoApiRoutes.AccountMe))
        {
            Assert.Equal(HttpStatusCode.OK, preMe.StatusCode);
            var profile = await preMe.Content.ReadFromJsonAsync<AccountProfileDto>(JsonOptions);
            Assert.Equal(2, profile?.ActiveSessionCount);
        }

        // Alice changes her password from session 2
        using var changeRes = await client.PostAsJsonAsync(
            TodoApiRoutes.AccountChangePassword,
            new ChangePasswordRequest
            {
                CurrentPassword = "Password123!",
                NewPassword = "NewStrongPassword456!",
                RememberMe = false
            },
            JsonOptions);

        Assert.Equal(HttpStatusCode.OK, changeRes.StatusCode);
        var changePayload = await changeRes.Content.ReadFromJsonAsync<ChangePasswordResponse>(JsonOptions);
        Assert.NotNull(changePayload);
        Assert.Equal(2, changePayload.RevokedSessionCount);
        Assert.False(string.IsNullOrWhiteSpace(changePayload.Session.AccessToken));
        Assert.NotEqual(aliceSession2.AccessToken, changePayload.Session.AccessToken);

        // 1. Old password can no longer log in
        using (var oldPwdLogin = await client.PostAsJsonAsync(
                   TodoApiRoutes.AuthLogin,
                   new LoginRequest { Email = "alice@example.com", Password = "Password123!" },
                   JsonOptions))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, oldPwdLogin.StatusCode);
        }

        // 2. Prior JWT access tokens from BOTH session 1 and session 2 are rejected (401)
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", aliceSession1.AccessToken);
        using (var oldJwt1Res = await client.GetAsync(TodoApiRoutes.AccountMe))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, oldJwt1Res.StatusCode);
        }

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", aliceSession2.AccessToken);
        using (var oldJwt2Res = await client.GetAsync(TodoApiRoutes.Todos))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, oldJwt2Res.StatusCode);
        }

        // 3. Prior refresh cookies from BOTH session 1 and session 2 are revoked (401)
        using (var refresh1Req = CreateRefreshRequest(aliceRefresh1, aliceCsrf1))
        using (var refresh1Res = await client.SendAsync(refresh1Req))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, refresh1Res.StatusCode);
        }

        using (var refresh2Req = CreateRefreshRequest(aliceRefresh2, aliceCsrf2))
        using (var refresh2Res = await client.SendAsync(refresh2Req))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, refresh2Res.StatusCode);
        }

        // 4. Verify RefreshTokens table persisted RevocationReason = "PasswordChanged"
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TodoDbContext>();
            var aliceTokens = await db.RefreshTokens
                .AsNoTracking()
                .Where(rt => rt.UserId == aliceSession1.User.Id)
                .ToListAsync();

            Assert.Equal(3, aliceTokens.Count); // 2 revoked + 1 freshly issued
            Assert.Equal(2, aliceTokens.Count(t => t.RevokedAtUtc != null && t.RevocationReason == "PasswordChanged"));
            Assert.Equal(1, aliceTokens.Count(t => t.RevokedAtUtc == null));
        }

        // 5. Newly issued session from change-password response works cleanly
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", changePayload.Session.AccessToken);
        using (var postMeRes = await client.GetAsync(TodoApiRoutes.AccountMe))
        {
            Assert.Equal(HttpStatusCode.OK, postMeRes.StatusCode);
            var postProfile = await postMeRes.Content.ReadFromJsonAsync<AccountProfileDto>(JsonOptions);
            Assert.Equal(1, postProfile?.ActiveSessionCount);
        }

        // 6. New password succeeds on login
        using (var newPwdLogin = await client.PostAsJsonAsync(
                   TodoApiRoutes.AuthLogin,
                   new LoginRequest { Email = "alice@example.com", Password = "NewStrongPassword456!" },
                   JsonOptions))
        {
            Assert.Equal(HttpStatusCode.OK, newPwdLogin.StatusCode);
        }

        // 7. Bob's independent account and session are NOT affected
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", bobSession.AccessToken);
        using (var bobMeRes = await client.GetAsync(TodoApiRoutes.AccountMe))
        {
            Assert.Equal(HttpStatusCode.OK, bobMeRes.StatusCode);
        }

        using (var bobRefreshReq = CreateRefreshRequest(bobRefresh, bobCsrf))
        using (var bobRefreshRes = await client.SendAsync(bobRefreshReq))
        {
            Assert.Equal(HttpStatusCode.OK, bobRefreshRes.StatusCode);
        }
    }

    private AccountApiFactory CreateFactory(string databaseFileName)
    {
        var dbPath = Path.Combine(_tempDirectory, databaseFileName);
        return new AccountApiFactory($"Data Source={dbPath}");
    }

    private static async Task<AuthSessionResponse> RegisterAsync(
        HttpClient client,
        string email,
        string password)
    {
        using var response = await client.PostAsJsonAsync(
            TodoApiRoutes.AuthRegister,
            new RegisterRequest { Email = email, Password = password },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var session = await response.Content.ReadFromJsonAsync<AuthSessionResponse>(JsonOptions);
        Assert.NotNull(session);
        return session;
    }

    private static async Task<(AuthSessionResponse Session, string RefreshToken, string CsrfToken)> RegisterWithCookiesAsync(
        HttpClient client,
        string email,
        string password,
        bool rememberMe)
    {
        using var response = await client.PostAsJsonAsync(
            TodoApiRoutes.AuthRegister,
            new RegisterRequest { Email = email, Password = password, RememberMe = rememberMe },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ExtractSessionAndCookiesAsync(response);
    }

    private static async Task<(AuthSessionResponse Session, string RefreshToken, string CsrfToken)> LoginWithCookiesAsync(
        HttpClient client,
        string email,
        string password,
        bool rememberMe)
    {
        using var response = await client.PostAsJsonAsync(
            TodoApiRoutes.AuthLogin,
            new LoginRequest { Email = email, Password = password, RememberMe = rememberMe },
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ExtractSessionAndCookiesAsync(response);
    }

    private static async Task<(AuthSessionResponse Session, string RefreshToken, string CsrfToken)> ExtractSessionAndCookiesAsync(
        HttpResponseMessage response)
    {
        var session = await response.Content.ReadFromJsonAsync<AuthSessionResponse>(JsonOptions);
        Assert.NotNull(session);

        var cookies = ParseSetCookies(response);
        var refreshToken = cookies[AuthOptions.RefreshCookieName].Value.Value!;
        var csrfToken = cookies[AuthOptions.CsrfCookieName].Value.Value!;
        return (session, refreshToken, csrfToken);
    }

    private static HttpRequestMessage CreateRefreshRequest(string refreshToken, string csrfToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, TodoApiRoutes.AuthRefresh);
        request.Headers.Add(
            "Cookie",
            $"{AuthOptions.RefreshCookieName}={refreshToken}; {AuthOptions.CsrfCookieName}={csrfToken}");
        request.Headers.Add(AuthOptions.CsrfHeaderName, csrfToken);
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

    private sealed class AccountApiFactory : WebApplicationFactory<Program>
    {
        private readonly string _connectionString;

        public AccountApiFactory(string connectionString)
        {
            _connectionString = connectionString;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = _connectionString,
                    ["Persistence:AutoMigrate"] = "true",
                    ["Auth:RateLimitPermitCount"] = "50",
                    ["Auth:RateLimitWindowSeconds"] = "60"
                });
            });
        }
    }
}
