using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using TodoApp.Api.Contracts;

namespace TodoApp.Api.Tests;

internal static class TestAuthHelper
{
    private static readonly JsonSerializerOptions JsonOptions = TodoJsonOptions.CreateDefault();

    public static async Task<HttpClient> CreateAuthenticatedClientAsync(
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

        return client;
    }
}
