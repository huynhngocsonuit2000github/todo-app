using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace TodoApp.Api.Persistence;

/// <summary>
/// Dependency injection and startup initialization helpers for SQLite persistence.
/// </summary>
public static class PersistenceExtensions
{
    /// <summary>
    /// Registers <see cref="TodoDbContext"/> configured with the SQLite provider and persistence options.
    /// </summary>
    public static IServiceCollection AddPersistence(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var persistenceSection = configuration.GetSection(PersistenceOptions.SectionName);

        services.AddOptions<PersistenceOptions>()
            .Bind(persistenceSection)
            .PostConfigure(options =>
            {
                var configuredConnectionString = configuration.GetConnectionString(PersistenceOptions.ConnectionStringName);
                if (!string.IsNullOrWhiteSpace(configuredConnectionString))
                {
                    options.ConnectionString = configuredConnectionString.Trim();
                }
                else if (string.IsNullOrWhiteSpace(options.ConnectionString))
                {
                    options.ConnectionString = PersistenceOptions.DefaultConnectionString;
                }
            });

        services.AddDbContext<TodoDbContext>((provider, options) =>
            options.UseSqlite(
                provider.GetRequiredService<IOptions<PersistenceOptions>>().Value.ConnectionString.Trim(),
                sqliteOptions => sqliteOptions.MigrationsAssembly(typeof(TodoDbContext).Assembly.GetName().Name)));

        return services;
    }

    /// <summary>
    /// Initializes the database on startup by applying pending EF Core migrations when enabled.
    /// </summary>
    public static WebApplication InitializeDatabase(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        using var scope = app.Services.CreateScope();
        var options = scope.ServiceProvider.GetRequiredService<IOptions<PersistenceOptions>>().Value;
        if (!options.AutoMigrate)
        {
            return app;
        }

        var dbContext = scope.ServiceProvider.GetRequiredService<TodoDbContext>();
        if (dbContext.Database.IsRelational())
        {
            SqliteConnectionHelper.EnsureDatabaseDirectoryExists(dbContext.Database.GetConnectionString());

            var hasLegacyRows = LegacyWorkspaceMigrationService
                .HasLegacyWorkspaceDataPendingOwnershipAsync(dbContext)
                .GetAwaiter()
                .GetResult();

            if (hasLegacyRows)
            {
                LegacyWorkspaceMigrationService.MigrateAsync(
                        dbContext,
                        new LegacyWorkspaceMigrationOptions
                        {
                            OwnerUserId = options.LegacyOwnerUserId,
                            OwnerEmail = options.LegacyOwnerEmail,
                            RequireConfirmedEmail = options.RequireVerifiedLegacyOwnerEmail
                        })
                    .GetAwaiter()
                    .GetResult();
            }
            else
            {
                dbContext.Database.Migrate();
            }
        }
        else
        {
            dbContext.Database.EnsureCreated();
        }

        return app;
    }
}
