namespace TodoApp.Api.Persistence;

/// <summary>
/// Strongly typed persistence configuration options for the SQLite database.
/// </summary>
public sealed class PersistenceOptions
{
    public const string SectionName = "Persistence";
    public const string ConnectionStringName = "DefaultConnection";
    public const string DefaultConnectionString = "Data Source=todoapp.db";

    public string ConnectionString { get; set; } = DefaultConnectionString;

    public bool AutoMigrate { get; set; } = true;

    public string? LegacyOwnerUserId { get; set; }

    public string? LegacyOwnerEmail { get; set; }

    public bool RequireVerifiedLegacyOwnerEmail { get; set; }
}
