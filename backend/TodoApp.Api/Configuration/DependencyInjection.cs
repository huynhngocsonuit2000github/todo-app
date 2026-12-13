using TodoApp.Api.Contracts;
using TodoApp.Api.Services;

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

        services.AddCors(options =>
        {
            options.AddPolicy(ApiOptions.CorsPolicyName, policy =>
            {
                var apiOptions = apiSection.Get<ApiOptions>() ?? new ApiOptions();
                var allowedOrigins = (apiOptions.Cors?.AllowedOrigins ?? Array.Empty<string>())
                    .Where(origin => !string.IsNullOrWhiteSpace(origin))
                    .Select(origin => origin.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();

                if (allowedOrigins.Length > 0)
                {
                    policy.WithOrigins(allowedOrigins)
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
                TodoJsonOptions.Configure(options.JsonSerializerOptions);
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
        services.AddScoped<ITodoReadService, TodoReadService>();
        services.AddScoped<ITodoCompletionService, TodoCompletionService>();
        services.AddScoped<ITodoStatisticsService, TodoStatisticsService>();
        services.AddScoped<ISubtaskService, SubtaskService>();

        return services;
    }
}
