using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TodoApp.Api.Configuration;
using TodoApp.Api.Controllers;
using TodoApp.Api.Persistence;
using Xunit;

namespace TodoApp.Api.Tests;

/// <summary>
/// Integration tests verifying API host startup, dependency registration, health endpoints, and CORS policy.
/// </summary>
public sealed class ApiStartupTests : IDisposable
{
    private readonly StartupApiFactory _factory = new();

    public void Dispose()
    {
        _factory.Dispose();
    }

    [Fact]
    public async Task GetHealth_ReturnsHealthyPlainText()
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync("/health");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", body);
    }

    [Fact]
    public async Task GetApiHealth_ReturnsHealthyCamelCaseJson()
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync("/api/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var rawJson = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(rawJson);
        Assert.True(document.RootElement.TryGetProperty("status", out _));
        Assert.True(document.RootElement.TryGetProperty("application", out _));
        Assert.True(document.RootElement.TryGetProperty("timestampUtc", out _));

        var payload = await response.Content.ReadFromJsonAsync<HealthStatusResponse>();
        Assert.NotNull(payload);
        Assert.Equal("Healthy", payload.Status);
        Assert.Equal("TodoApp.Api", payload.Application);
        Assert.NotEqual(default, payload.TimestampUtc);
    }

    [Fact]
    public void Services_ResolveTimeProviderAndApiOptions()
    {
        using var scope = _factory.Services.CreateScope();

        var timeProvider = scope.ServiceProvider.GetService<TimeProvider>();
        var apiOptions = scope.ServiceProvider.GetService<IOptions<ApiOptions>>();

        Assert.Same(TimeProvider.System, timeProvider);
        Assert.NotNull(apiOptions);
        Assert.Equal("TodoApp.Api", apiOptions.Value.ApplicationName);
        Assert.Contains("http://localhost:4200", apiOptions.Value.Cors.AllowedOrigins);
    }

    [Fact]
    public async Task Cors_AllowsConfiguredOrigin()
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Options, "/api/health");
        request.Headers.Add("Origin", "http://localhost:4200");
        request.Headers.Add("Access-Control-Request-Method", "GET");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.True(response.Headers.TryGetValues("Access-Control-Allow-Origin", out var allowedOrigins));
        Assert.Contains("http://localhost:4200", allowedOrigins);
    }

    [Fact]
    public async Task Cors_RejectsUnconfiguredOrigin()
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/health");
        request.Headers.Add("Origin", "https://untrusted.example");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task Cors_WhenNoOriginsConfigured_DoesNotAllowAnyOrigin()
    {
        using var factory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.Sources.Clear();
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["AllowedHosts"] = "*",
                    ["Api:ApplicationName"] = "TodoApp.Api",
                    [$"ConnectionStrings:{PersistenceOptions.ConnectionStringName}"] = $"Data Source={_factory.DatabasePath}",
                    [$"{PersistenceOptions.SectionName}:AutoMigrate"] = "false"
                });
            });
        });

        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/health");
        request.Headers.Add("Origin", "http://localhost:4200");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    private sealed class StartupApiFactory : WebApplicationFactory<Program>
    {
        public string DatabasePath { get; } = Path.Combine(
            Path.GetTempPath(),
            $"todoapp-startup-tests-{Guid.NewGuid():N}.db");

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [$"ConnectionStrings:{PersistenceOptions.ConnectionStringName}"] = $"Data Source={DatabasePath}",
                    [$"{PersistenceOptions.SectionName}:AutoMigrate"] = "true"
                });
            });
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);

            if (disposing)
            {
                SqliteConnection.ClearAllPools();
                TryDeleteFile(DatabasePath);
                TryDeleteFile($"{DatabasePath}-shm");
                TryDeleteFile($"{DatabasePath}-wal");
            }
        }

        private static void TryDeleteFile(string path)
        {
            if (!File.Exists(path))
            {
                return;
            }

            try
            {
                File.Delete(path);
            }
            catch (IOException)
            {
            }
        }
    }
}
