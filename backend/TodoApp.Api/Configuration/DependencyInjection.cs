using System.Text.Json;

namespace TodoApp.Api.Configuration;

/// <summary>
/// Dependency injection registration helpers for API and application services.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Registers API framework, JSON, CORS, routing, health check, and options services.
    /// </summary>
    public static IServiceCollection AddApiConfiguration(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var apiSection = configuration.GetSection(ApiOptions.SectionName);
        services.AddOptions<ApiOptions>()
            .Bind(apiSection);

        var apiOptions = apiSection.Get<ApiOptions>() ?? new ApiOptions();
        var allowedOrigins = apiOptions.Cors.AllowedOrigins
            .Where(origin => !string.IsNullOrWhiteSpace(origin))
            .ToArray();

        services.AddCors(options =>
        {
            options.AddPolicy(ApiOptions.CorsPolicyName, policy =>
            {
                if (allowedOrigins.Length > 0)
                {
                    policy.WithOrigins(allowedOrigins)
                        .AllowAnyHeader()
                        .AllowAnyMethod();
                }
                else
                {
                    policy.AllowAnyOrigin()
                        .AllowAnyHeader()
                        .AllowAnyMethod();
                }
            });
        });

        services.AddRouting(options =>
        {
            options.LowercaseUrls = true;
        });

        services.AddControllers()
            .AddJsonOptions(options =>
            {
                options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
                options.JsonSerializerOptions.DictionaryKeyPolicy = JsonNamingPolicy.CamelCase;
            });

        services.AddProblemDetails();
        services.AddEndpointsApiExplorer();
        services.AddHealthChecks();

        return services;
    }

    /// <summary>
    /// Registers core application services and cross-cutting dependencies.
    /// </summary>
    public static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton(TimeProvider.System);

        return services;
    }
}
