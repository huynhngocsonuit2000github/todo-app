using Microsoft.Data.Sqlite;

namespace TodoApp.Api.Persistence;

/// <summary>
/// Helper utilities for preparing file-backed SQLite database connections.
/// </summary>
public static class SqliteConnectionHelper
{
    /// <summary>
    /// Ensures the parent directory exists for a file-backed SQLite connection string.
    /// No-op for in-memory or URI-based SQLite connections.
    /// </summary>
    public static void EnsureDatabaseDirectoryExists(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        var builder = new SqliteConnectionStringBuilder(connectionString);
        var dataSource = builder.DataSource?.Trim();

        if (string.IsNullOrWhiteSpace(dataSource)
            || builder.Mode == SqliteOpenMode.Memory
            || string.Equals(dataSource, ":memory:", StringComparison.OrdinalIgnoreCase)
            || dataSource.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var fullPath = Path.GetFullPath(dataSource);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }
    }
}
