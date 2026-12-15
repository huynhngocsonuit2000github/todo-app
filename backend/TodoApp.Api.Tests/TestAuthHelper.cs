using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using TodoApp.Api.Contracts;
using TodoApp.Api.Entities;
using TodoApp.Api.Persistence;

namespace TodoApp.Api.Tests;

internal sealed record AuthenticatedUserSession(HttpClient Client, string UserId, string Email) : IDisposable
{
    public void Dispose() => Client.Dispose();
}

internal static class TestAuthHelper
{
    private static readonly JsonSerializerOptions JsonOptions = TodoJsonOptions.CreateDefault();

    public static async Task<HttpClient> CreateAuthenticatedClientAsync(
        WebApplicationFactory<Program> factory,
        string? email = null)
    {
        var session = await CreateAuthenticatedSessionAsync(factory, email);
        return session.Client;
    }

    public static async Task<AuthenticatedUserSession> CreateAuthenticatedSessionAsync(
        WebApplicationFactory<Program> factory,
        string? email = null)
    {
        var client = factory.CreateClient();
        var accountEmail = email ?? $"test-{Guid.NewGuid():N}@example.com";

        using var registerResponse = await client.PostAsJsonAsync(
            TodoApiRoutes.AuthRegister,
            new RegisterRequest
            {
                Email = accountEmail,
                Password = "Password123!",
                RememberMe = false
            },
            JsonOptions);

        if (registerResponse.StatusCode != HttpStatusCode.Created)
        {
            var body = await registerResponse.Content.ReadAsStringAsync();
            throw new InvalidOperationException(
                $"Failed to register test user '{accountEmail}': {(int)registerResponse.StatusCode} {body}");
        }

        var session = await registerResponse.Content.ReadFromJsonAsync<AuthSessionResponse>(JsonOptions);
        if (session is null || string.IsNullOrWhiteSpace(session.AccessToken))
        {
            throw new InvalidOperationException("Registration did not return a valid access token.");
        }

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", session.AccessToken);

        return new AuthenticatedUserSession(client, session.User.Id, session.User.Email);
    }

    public static async Task<AuthenticatedUserSession> LoginAuthenticatedSessionAsync(
        WebApplicationFactory<Program> factory,
        string email,
        string password = "Password123!")
    {
        var client = factory.CreateClient();
        using var loginResponse = await client.PostAsJsonAsync(
            TodoApiRoutes.AuthLogin,
            new LoginRequest
            {
                Email = email,
                Password = password,
                RememberMe = false
            },
            JsonOptions);

        if (loginResponse.StatusCode != HttpStatusCode.OK)
        {
            var body = await loginResponse.Content.ReadAsStringAsync();
            throw new InvalidOperationException(
                $"Failed to login test user '{email}': {(int)loginResponse.StatusCode} {body}");
        }

        var session = await loginResponse.Content.ReadFromJsonAsync<AuthSessionResponse>(JsonOptions);
        if (session is null || string.IsNullOrWhiteSpace(session.AccessToken))
        {
            throw new InvalidOperationException("Login did not return a valid access token.");
        }

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", session.AccessToken);

        return new AuthenticatedUserSession(client, session.User.Id, session.User.Email);
    }

    public static async Task<ApplicationUser> SeedUserAsync(
        TodoDbContext dbContext,
        string? email = null,
        bool emailConfirmed = true)
    {
        var accountEmail = (email ?? $"seed-{Guid.NewGuid():N}@example.com").Trim().ToLowerInvariant();
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid().ToString(),
            UserName = accountEmail,
            NormalizedUserName = accountEmail.ToUpperInvariant(),
            Email = accountEmail,
            NormalizedEmail = accountEmail.ToUpperInvariant(),
            EmailConfirmed = emailConfirmed,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            ConcurrencyStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = DateTime.UtcNow
        };

        dbContext.Users.Add(user);
        await dbContext.SaveChangesAsync();
        return user;
    }
}
