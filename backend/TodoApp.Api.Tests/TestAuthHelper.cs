using System.Data;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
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

        if (dbContext.Database.IsRelational() &&
            !await ColumnExistsAsync(dbContext, "AspNetUsers", nameof(ApplicationUser.DisplayName)))
        {
            await InsertLegacyUserWithoutDisplayNameAsync(dbContext, user);
            dbContext.Attach(user);
            return user;
        }

        dbContext.Users.Add(user);
        await dbContext.SaveChangesAsync();
        return user;
    }

    private static async Task<bool> ColumnExistsAsync(
        TodoDbContext dbContext,
        string tableName,
        string columnName)
    {
        var connection = dbContext.Database.GetDbConnection();
        var shouldClose = connection.State != ConnectionState.Open;
        if (shouldClose)
        {
            await connection.OpenAsync();
        }

        try
        {
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = $"PRAGMA table_info('{tableName.Replace("'", "''", StringComparison.Ordinal)}');";
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                if (string.Equals(reader.GetString(1), columnName, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
        finally
        {
            if (shouldClose)
            {
                await connection.CloseAsync();
            }
        }
    }

    private static async Task InsertLegacyUserWithoutDisplayNameAsync(
        TodoDbContext dbContext,
        ApplicationUser user)
    {
        var connection = dbContext.Database.GetDbConnection();
        var shouldClose = connection.State != ConnectionState.Open;
        if (shouldClose)
        {
            await connection.OpenAsync();
        }

        try
        {
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = """
                INSERT INTO AspNetUsers (
                    Id, CreatedAtUtc, UserName, NormalizedUserName, Email, NormalizedEmail,
                    EmailConfirmed, PasswordHash, SecurityStamp, ConcurrencyStamp,
                    PhoneNumber, PhoneNumberConfirmed, TwoFactorEnabled, LockoutEnd,
                    LockoutEnabled, AccessFailedCount
                )
                VALUES (
                    $id, $createdAtUtc, $userName, $normalizedUserName, $email, $normalizedEmail,
                    $emailConfirmed, $passwordHash, $securityStamp, $concurrencyStamp,
                    $phoneNumber, $phoneNumberConfirmed, $twoFactorEnabled, $lockoutEnd,
                    $lockoutEnabled, $accessFailedCount
                );
                """;

            AddParameter(cmd, "$id", user.Id);
            AddParameter(cmd, "$createdAtUtc", user.CreatedAtUtc.ToString("yyyy-MM-dd HH:mm:ss.fffffff", CultureInfo.InvariantCulture));
            AddParameter(cmd, "$userName", (object?)user.UserName ?? DBNull.Value);
            AddParameter(cmd, "$normalizedUserName", (object?)user.NormalizedUserName ?? DBNull.Value);
            AddParameter(cmd, "$email", (object?)user.Email ?? DBNull.Value);
            AddParameter(cmd, "$normalizedEmail", (object?)user.NormalizedEmail ?? DBNull.Value);
            AddParameter(cmd, "$emailConfirmed", user.EmailConfirmed ? 1 : 0);
            AddParameter(cmd, "$passwordHash", (object?)user.PasswordHash ?? DBNull.Value);
            AddParameter(cmd, "$securityStamp", (object?)user.SecurityStamp ?? DBNull.Value);
            AddParameter(cmd, "$concurrencyStamp", (object?)user.ConcurrencyStamp ?? DBNull.Value);
            AddParameter(cmd, "$phoneNumber", (object?)user.PhoneNumber ?? DBNull.Value);
            AddParameter(cmd, "$phoneNumberConfirmed", user.PhoneNumberConfirmed ? 1 : 0);
            AddParameter(cmd, "$twoFactorEnabled", user.TwoFactorEnabled ? 1 : 0);
            AddParameter(cmd, "$lockoutEnd", user.LockoutEnd.HasValue ? user.LockoutEnd.Value.ToString("O", CultureInfo.InvariantCulture) : DBNull.Value);
            AddParameter(cmd, "$lockoutEnabled", user.LockoutEnabled ? 1 : 0);
            AddParameter(cmd, "$accessFailedCount", user.AccessFailedCount);

            await cmd.ExecuteNonQueryAsync();
        }
        finally
        {
            if (shouldClose)
            {
                await connection.CloseAsync();
            }
        }
    }

    private static void AddParameter(System.Data.Common.DbCommand cmd, string name, object value)
    {
        var param = cmd.CreateParameter();
        param.ParameterName = name;
        param.Value = value;
        cmd.Parameters.Add(param);
    }
}
