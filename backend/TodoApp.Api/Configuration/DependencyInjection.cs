using System.Diagnostics;
using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using TodoApp.Api.Contracts;
using TodoApp.Api.Entities;
using TodoApp.Api.Persistence;
using TodoApp.Api.Services;

namespace TodoApp.Api.Configuration;

/// <summary>
/// Dependency injection registration helpers for API, authentication, and application services.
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
                        .AllowAnyMethod()
                        .AllowCredentials();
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
    /// Registers ASP.NET Core Identity, JWT Bearer authentication, authorization, and auth rate limiting.
    /// </summary>
    public static IServiceCollection AddAuthConfiguration(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<AuthOptions>()
            .Bind(configuration.GetSection(AuthOptions.SectionName));

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IJwtSigningKeyProvider, JwtSigningKeyProvider>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IAccountService, AccountService>();

        services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequiredLength = TodoContractConstants.PasswordMinLength;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddEntityFrameworkStores<TodoDbContext>()
            .AddDefaultTokenProviders();

        services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
                options.DefaultScheme = JwtBearerDefaults.AuthenticationScheme;
            })
            .AddJwtBearer();

        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .PostConfigure<IOptions<AuthOptions>, IJwtSigningKeyProvider, TimeProvider>(
                (jwtOptions, authOptionsAccessor, keyProvider, timeProvider) =>
                {
                    var authOptions = authOptionsAccessor.Value;
                    jwtOptions.RequireHttpsMetadata = false;
                    jwtOptions.SaveToken = false;
                    jwtOptions.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidIssuer = authOptions.Issuer,
                        ValidateAudience = true,
                        ValidAudience = authOptions.Audience,
                        ValidateIssuerSigningKey = true,
                        IssuerSigningKey = keyProvider.GetSigningKey(),
                        ValidateLifetime = true,
                        ClockSkew = TimeSpan.Zero,
                        LifetimeValidator = (notBefore, expires, _, _) =>
                        {
                            if (!expires.HasValue)
                            {
                                return false;
                            }

                            var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
                            if (notBefore.HasValue && nowUtc < notBefore.Value)
                            {
                                return false;
                            }

                            return nowUtc < expires.Value;
                        }
                    };

                    jwtOptions.Events = new JwtBearerEvents
                    {
                        OnTokenValidated = async context =>
                        {
                            var principal = context.Principal;
                            var userId = principal?.FindFirstValue(ClaimTypes.NameIdentifier)
                                ?? principal?.FindFirstValue(JwtRegisteredClaimNames.Sub);
                            var tokenSecurityStamp = principal?.FindFirstValue(AuthService.SecurityStampClaimType);

                            if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(tokenSecurityStamp))
                            {
                                context.Fail("Invalid session claims.");
                                return;
                            }

                            var dbContext = context.HttpContext.RequestServices.GetRequiredService<TodoDbContext>();
                            var currentSecurityStamp = await dbContext.Users
                                .AsNoTracking()
                                .Where(u => u.Id == userId)
                                .Select(u => u.SecurityStamp)
                                .SingleOrDefaultAsync(context.HttpContext.RequestAborted);

                            if (string.IsNullOrWhiteSpace(currentSecurityStamp) ||
                                !string.Equals(tokenSecurityStamp, currentSecurityStamp, StringComparison.Ordinal))
                            {
                                context.Fail("Session has been revoked.");
                            }
                        },
                        OnChallenge = async context =>
                        {
                            context.HandleResponse();
                            if (context.Response.HasStarted)
                            {
                                return;
                            }

                            var traceId = Activity.Current?.Id ?? context.HttpContext.TraceIdentifier;
                            var error = ApiErrorResponse.Unauthorized(
                                "Authentication is required or the provided access token is invalid or expired.",
                                context.Request.Path.Value,
                                traceId);

                            await WriteProblemResponseAsync(
                                context.Response,
                                error,
                                context.HttpContext.RequestAborted);
                        },
                        OnForbidden = async context =>
                        {
                            if (context.Response.HasStarted)
                            {
                                return;
                            }

                            var traceId = Activity.Current?.Id ?? context.HttpContext.TraceIdentifier;
                            var error = ApiErrorResponse.Forbidden(
                                "You do not have permission to access this resource.",
                                context.Request.Path.Value,
                                traceId);

                            await WriteProblemResponseAsync(
                                context.Response,
                                error,
                                context.HttpContext.RequestAborted);
                        }
                    };
                });

        services.AddAuthorization();

        services.AddRateLimiter(rateLimiterOptions =>
        {
            rateLimiterOptions.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            rateLimiterOptions.OnRejected = async (context, cancellationToken) =>
            {
                if (context.HttpContext.Response.HasStarted)
                {
                    return;
                }

                var authOptions = context.HttpContext.RequestServices.GetRequiredService<IOptions<AuthOptions>>().Value;
                var retryAfterSeconds = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter)
                    ? Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds))
                    : Math.Max(1, authOptions.RateLimitWindowSeconds);

                context.HttpContext.Response.Headers.RetryAfter =
                    retryAfterSeconds.ToString(CultureInfo.InvariantCulture);

                var traceId = Activity.Current?.Id ?? context.HttpContext.TraceIdentifier;
                var error = ApiErrorResponse.RateLimitExceeded(
                    "Too many authentication requests. Please try again later.",
                    context.HttpContext.Request.Path.Value,
                    traceId);

                await WriteProblemResponseAsync(
                    context.HttpContext.Response,
                    error,
                    cancellationToken);
            };

            rateLimiterOptions.AddPolicy(AuthOptions.AuthRateLimitPolicyName, httpContext =>
            {
                var authOptions = httpContext.RequestServices.GetRequiredService<IOptions<AuthOptions>>().Value;
                var permitLimit = Math.Max(1, authOptions.RateLimitPermitCount);
                var windowSeconds = Math.Max(1, authOptions.RateLimitWindowSeconds);
                var partitionKey = httpContext.Connection.RemoteIpAddress?.ToString() ?? "local-client";

                return RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey,
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = permitLimit,
                        Window = TimeSpan.FromSeconds(windowSeconds),
                        QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                        QueueLimit = 0,
                        AutoReplenishment = true
                    });
            });
        });

        return services;
    }

    /// <summary>
    /// Registers core application services and cross-cutting dependencies.
    /// </summary>
    public static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<ITodoReadService, TodoReadService>();
        services.AddScoped<ITodoCompletionService, TodoCompletionService>();
        services.AddScoped<ITodoStatisticsService, TodoStatisticsService>();
        services.AddScoped<ISubtaskService, SubtaskService>();
        services.AddScoped<IProjectAuthorizationService, ProjectAuthorizationService>();
        services.AddScoped<IProjectService, ProjectService>();
        services.AddScoped<IIssueHistoryWriter, IssueHistoryWriter>();
        services.AddScoped<IIssueService, IssueService>();
        services.AddScoped<IIssueLinkService, IssueLinkService>();
        services.AddScoped<IIssueCommentService, IssueCommentService>();
        services.AddScoped<ISprintService, SprintService>();
        services.AddScoped<IProjectReportService, ProjectReportService>();

        return services;
    }

    private static Task WriteProblemResponseAsync(
        HttpResponse response,
        ApiErrorResponse error,
        CancellationToken cancellationToken)
    {
        response.StatusCode = error.Status;
        return response.WriteAsJsonAsync(
            error,
            TodoJsonOptions.CreateDefault(),
            "application/problem+json",
            cancellationToken);
    }
}
