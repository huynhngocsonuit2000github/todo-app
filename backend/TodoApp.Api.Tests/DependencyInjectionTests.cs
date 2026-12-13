using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TodoApp.Api.Configuration;
using Xunit;

namespace TodoApp.Api.Tests;

/// <summary>
/// Unit tests for API options binding and dependency injection configuration.
/// </summary>
public sealed class DependencyInjectionTests
{
    [Fact]
    public void CorsSettings_DefaultsToEmptyAllowedOrigins()
    {
        var settings = new CorsSettings();

        Assert.Empty(settings.AllowedOrigins);
    }

    [Fact]
    public void AddApiConfiguration_WithBlankOrigins_FailsClosed()
    {
        var configuration = BuildConfiguration(new Dictionary<string, string?>
        {
            ["Api:Cors:AllowedOrigins:0"] = "",
            ["Api:Cors:AllowedOrigins:1"] = "   "
        });

        var policy = BuildCorsPolicy(configuration);

        Assert.NotNull(policy);
        Assert.False(policy.AllowAnyOrigin);
        Assert.Empty(policy.Origins);
    }

    [Fact]
    public void AddApiConfiguration_WithMissingCorsSection_FailsClosed()
    {
        var configuration = BuildConfiguration(new Dictionary<string, string?>
        {
            ["Api:ApplicationName"] = "TodoApp.Api"
        });

        var policy = BuildCorsPolicy(configuration);

        Assert.NotNull(policy);
        Assert.False(policy.AllowAnyOrigin);
        Assert.Empty(policy.Origins);
    }

    [Fact]
    public void AddApiConfiguration_WithConfiguredOrigins_TrimsAndDeduplicates()
    {
        var configuration = BuildConfiguration(new Dictionary<string, string?>
        {
            ["Api:Cors:AllowedOrigins:0"] = " http://localhost:4200 ",
            ["Api:Cors:AllowedOrigins:1"] = "http://localhost:4200",
            ["Api:Cors:AllowedOrigins:2"] = "https://app.example.com"
        });

        var policy = BuildCorsPolicy(configuration);

        Assert.NotNull(policy);
        Assert.False(policy.AllowAnyOrigin);
        Assert.Equal(2, policy.Origins.Count);
        Assert.Contains("http://localhost:4200", policy.Origins);
        Assert.Contains("https://app.example.com", policy.Origins);
    }

    [Fact]
    public void AddApiConfiguration_ThrowsOnNullArguments()
    {
        var services = new ServiceCollection();
        var configuration = BuildConfiguration(new Dictionary<string, string?>());

        Assert.Throws<ArgumentNullException>(() =>
            ((IServiceCollection)null!).AddApiConfiguration(configuration));
        Assert.Throws<ArgumentNullException>(() =>
            services.AddApiConfiguration(null!));
    }

    [Fact]
    public void AddApplicationServices_ThrowsOnNullServices()
    {
        Assert.Throws<ArgumentNullException>(() =>
            ((IServiceCollection)null!).AddApplicationServices());
    }

    private static IConfiguration BuildConfiguration(IDictionary<string, string?> values)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(values)
            .Build();
    }

    private static CorsPolicy? BuildCorsPolicy(IConfiguration configuration)
    {
        var services = new ServiceCollection();
        services.AddApiConfiguration(configuration);

        using var provider = services.BuildServiceProvider();
        var corsOptions = provider.GetRequiredService<IOptions<CorsOptions>>().Value;
        return corsOptions.GetPolicy(ApiOptions.CorsPolicyName);
    }
}
