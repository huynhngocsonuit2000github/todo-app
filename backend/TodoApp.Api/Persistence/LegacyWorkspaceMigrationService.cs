using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace TodoApp.Api.Persistence;

/// <summary>
/// Options governing legacy SQLite workspace ownership migration.
/// </summary>
public sealed record LegacyWorkspaceMigrationOptions
{
    public string? OwnerUserId { get; init; }

    public string? OwnerEmail { get; init; }

    public bool RequireConfirmedEmail { get; init; }

    public string? BackupFilePath { get; init; }

    public bool RestoreBackupOnFailure { get; init; } = true;
}

/// <summary>
/// Snapshot of workspace row counts and relational link counts used for migration verification.
/// </summary>
public sealed record WorkspaceDataCounts(
    int TodosCount,
    int CategoriesCount,
    int TagsCount,
    int SubtasksCount,
    int TodoTagsCount,
    int TodosWithCategoryCount);

/// <summary>
/// Result returned after completing or verifying legacy workspace ownership migration.
/// </summary>
public sealed record LegacyWorkspaceMigrationResult(
    bool LegacyDataMigrated,
    string? BackupFilePath,
    string? DesignatedOwnerUserId,
    string? DesignatedOwnerEmail,
    WorkspaceDataCounts PreMigrationCounts,
    WorkspaceDataCounts PostMigrationCounts);

/// <summary>
/// Performs fail-closed, backed-up, transactional migration of legacy single-tenant SQLite workspace
/// data to an explicitly designated verified owner account.
/// </summary>
public static class LegacyWorkspaceMigrationService
{
    public const string WorkspaceOwnershipMigrationId = "20261215140000_AddWorkspaceOwnership";

    /// <summary>
    /// Creates an online SQLite backup of a file-backed database. Returns <see langword="null"/> for in-memory connections.
    /// </summary>
    public static async Task<string?> CreateBackupAsync(
        string? connectionString,
        string? backupFilePath = null,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetDatabaseFilePath(connectionString, out var sourcePath))
        {
            return null;
        }

        if (!File.Exists(sourcePath))
        {
            return null;
        }

        var targetPath = string.IsNullOrWhiteSpace(backupFilePath)
            ? $"{sourcePath}.pre-ownership-{DateTime.UtcNow:yyyyMMddHHmmssfff}.bak"
            : Path.GetFullPath(backupFilePath);

        var targetDirectory = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrWhiteSpace(targetDirectory))
        {
            Directory.CreateDirectory(targetDirectory);
        }

        if (File.Exists(targetPath))
        {
            File.Delete(targetPath);
        }

        var sourceConnectionString = new SqliteConnectionStringBuilder(connectionString!)
        {
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false
        }.ToString();

        var destinationConnectionString = new SqliteConnectionStringBuilder
        {
            DataSource = targetPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false
        }.ToString();

        await using var sourceConnection = new SqliteConnection(sourceConnectionString);
        await sourceConnection.OpenAsync(cancellationToken);

        await using var destinationConnection = new SqliteConnection(destinationConnectionString);
        await destinationConnection.OpenAsync(cancellationToken);

        sourceConnection.BackupDatabase(destinationConnection);
        return targetPath;
    }

    /// <summary>
    /// Restores a file-backed SQLite database from a previously created backup file.
    /// </summary>
    public static async Task RestoreBackupAsync(
        string backupFilePath,
        string targetConnectionString,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(backupFilePath))
        {
            throw new ArgumentException("Backup file path is required.", nameof(backupFilePath));
        }

        if (!File.Exists(backupFilePath))
        {
            throw new FileNotFoundException("SQLite backup file was not found.", backupFilePath);
        }

        if (!TryGetDatabaseFilePath(targetConnectionString, out var targetPath))
        {
            throw new InvalidOperationException("Target connection string must refer to a file-backed SQLite database.");
        }

        SqliteConnection.ClearAllPools();

        var backupConnectionString = new SqliteConnectionStringBuilder
        {
            DataSource = Path.GetFullPath(backupFilePath),
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false
        }.ToString();

        var restoreTargetConnectionString = new SqliteConnectionStringBuilder
        {
            DataSource = targetPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false
        }.ToString();

        await using var backupConnection = new SqliteConnection(backupConnectionString);
        await backupConnection.OpenAsync(cancellationToken);

        await using var targetConnection = new SqliteConnection(restoreTargetConnectionString);
        await targetConnection.OpenAsync(cancellationToken);

        backupConnection.BackupDatabase(targetConnection);
    }

    /// <summary>
    /// Inspects whether an existing SQLite database contains legacy unowned workspace rows while
    /// <see cref="WorkspaceOwnershipMigrationId"/> is still pending.
    /// </summary>
    public static async Task<bool> HasLegacyWorkspaceDataPendingOwnershipAsync(
        TodoDbContext dbContext,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dbContext);

        if (!dbContext.Database.IsRelational())
        {
            return false;
        }

        var pending = await dbContext.Database.GetPendingMigrationsAsync(cancellationToken);
        if (!pending.Contains(WorkspaceOwnershipMigrationId, StringComparer.Ordinal))
        {
            return false;
        }

        var connection = dbContext.Database.GetDbConnection();
        var shouldClose = connection.State != System.Data.ConnectionState.Open;
        if (shouldClose)
        {
            await connection.OpenAsync(cancellationToken);
        }

        try
        {
            var counts = await ReadWorkspaceCountsAsync(connection, cancellationToken);
            return counts.TodosCount > 0 || counts.CategoriesCount > 0 || counts.TagsCount > 0;
        }
        finally
        {
            if (shouldClose)
            {
                await connection.CloseAsync();
            }
        }
    }

    /// <summary>
    /// Migrates the database to the latest schema while preserving existing legacy rows under an
    /// explicitly designated verified owner, backing up beforehand and verifying row counts and
    /// relational integrity afterwards. Fails closed if legacy data exists without a designated verified owner.
    /// </summary>
    public static async Task<LegacyWorkspaceMigrationResult> MigrateAsync(
        TodoDbContext dbContext,
        LegacyWorkspaceMigrationOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(options);

        if (!dbContext.Database.IsRelational())
        {
            await dbContext.Database.EnsureCreatedAsync(cancellationToken);
            var emptyCounts = new WorkspaceDataCounts(0, 0, 0, 0, 0, 0);
            return new LegacyWorkspaceMigrationResult(false, null, null, null, emptyCounts, emptyCounts);
        }

        var connectionString = dbContext.Database.GetConnectionString();
        SqliteConnectionHelper.EnsureDatabaseDirectoryExists(connectionString);

        var pendingMigrations = (await dbContext.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
        var ownershipPending = pendingMigrations.Contains(WorkspaceOwnershipMigrationId, StringComparer.Ordinal);

        var connection = dbContext.Database.GetDbConnection();
        var openedHere = connection.State != System.Data.ConnectionState.Open;
        if (openedHere)
        {
            await connection.OpenAsync(cancellationToken);
        }

        WorkspaceDataCounts preCounts;
        bool hasLegacyRows;
        try
        {
            preCounts = await ReadWorkspaceCountsAsync(connection, cancellationToken);
            hasLegacyRows = ownershipPending &&
                            (preCounts.TodosCount > 0 || preCounts.CategoriesCount > 0 || preCounts.TagsCount > 0);
        }
        finally
        {
            if (openedHere)
            {
                await connection.CloseAsync();
            }
        }

        if (!hasLegacyRows)
        {
            await dbContext.Database.MigrateAsync(cancellationToken);
            var postCounts = await ReadCountsFromContextAsync(dbContext, cancellationToken);
            return new LegacyWorkspaceMigrationResult(false, null, null, null, preCounts, postCounts);
        }

        if (string.IsNullOrWhiteSpace(options.OwnerUserId) &&
            string.IsNullOrWhiteSpace(options.OwnerEmail))
        {
            throw new InvalidOperationException(
                "Legacy workspace data detected in SQLite database, but no designated owner was configured. " +
                "Migration failed closed. Specify Persistence:LegacyOwnerEmail or Persistence:LegacyOwnerUserId " +
                "to assign existing data to an explicitly verified owner.");
        }

        var backupPath = await CreateBackupAsync(connectionString, options.BackupFilePath, cancellationToken);

        try
        {
            var (verifiedOwnerId, verifiedOwnerEmail) =
                await ResolveVerifiedOwnerAsync(dbContext, options, cancellationToken);

            using (LegacyMigrationScope.Begin(verifiedOwnerId))
            {
                await dbContext.Database.MigrateAsync(cancellationToken);
            }

            var postCounts = await ReadCountsFromContextAsync(dbContext, cancellationToken);
            await VerifyMigrationIntegrityAsync(dbContext, verifiedOwnerId, preCounts, postCounts, cancellationToken);

            return new LegacyWorkspaceMigrationResult(
                LegacyDataMigrated: true,
                BackupFilePath: backupPath,
                DesignatedOwnerUserId: verifiedOwnerId,
                DesignatedOwnerEmail: verifiedOwnerEmail,
                PreMigrationCounts: preCounts,
                PostMigrationCounts: postCounts);
        }
        catch
        {
            if (options.RestoreBackupOnFailure &&
                !string.IsNullOrWhiteSpace(backupPath) &&
                !string.IsNullOrWhiteSpace(connectionString))
            {
                await dbContext.Database.CloseConnectionAsync();
                await RestoreBackupAsync(backupPath, connectionString, cancellationToken);
            }

            throw;
        }
    }

    private static async Task<(string UserId, string Email)> ResolveVerifiedOwnerAsync(
        TodoDbContext dbContext,
        LegacyWorkspaceMigrationOptions options,
        CancellationToken cancellationToken)
    {
        var connection = dbContext.Database.GetDbConnection();
        var openedHere = connection.State != System.Data.ConnectionState.Open;
        if (openedHere)
        {
            await connection.OpenAsync(cancellationToken);
        }

        try
        {
            if (!await TableExistsAsync(connection, "AspNetUsers", cancellationToken))
            {
                throw new InvalidOperationException(
                    "AspNetUsers table does not exist. Apply Identity schema migration and register/verify the designated owner account before migrating legacy workspace data.");
            }

            var hasUserId = !string.IsNullOrWhiteSpace(options.OwnerUserId);
            var hasEmail = !string.IsNullOrWhiteSpace(options.OwnerEmail);
            var trimmedUserId = options.OwnerUserId?.Trim();
            var normalizedEmail = options.OwnerEmail?.Trim().ToUpperInvariant();

            await using var cmd = connection.CreateCommand();
            if (hasUserId && hasEmail)
            {
                cmd.CommandText = """
                    SELECT Id, Email, EmailConfirmed, LockoutEnabled, LockoutEnd
                    FROM AspNetUsers
                    WHERE Id = $userId AND NormalizedEmail = $normalizedEmail;
                    """;
                AddParameter(cmd, "$userId", trimmedUserId!);
                AddParameter(cmd, "$normalizedEmail", normalizedEmail!);
            }
            else if (hasUserId)
            {
                cmd.CommandText = """
                    SELECT Id, Email, EmailConfirmed, LockoutEnabled, LockoutEnd
                    FROM AspNetUsers
                    WHERE Id = $userId;
                    """;
                AddParameter(cmd, "$userId", trimmedUserId!);
            }
            else
            {
                cmd.CommandText = """
                    SELECT Id, Email, EmailConfirmed, LockoutEnabled, LockoutEnd
                    FROM AspNetUsers
                    WHERE NormalizedEmail = $normalizedEmail;
                    """;
                AddParameter(cmd, "$normalizedEmail", normalizedEmail!);
            }

            var matches = new List<(string Id, string Email, bool EmailConfirmed, bool LockoutEnabled, string? LockoutEnd)>();
            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var id = reader.GetString(0);
                var email = reader.IsDBNull(1) ? string.Empty : reader.GetString(1);
                var emailConfirmed = reader.GetInt32(2) != 0;
                var lockoutEnabled = reader.GetInt32(3) != 0;
                var lockoutEnd = reader.IsDBNull(4) ? null : reader.GetString(4);
                matches.Add((id, email, emailConfirmed, lockoutEnabled, lockoutEnd));
            }

            if (matches.Count == 0)
            {
                throw new InvalidOperationException(
                    "Designated legacy workspace owner account was not found in AspNetUsers. Migration failed closed.");
            }

            if (matches.Count > 1)
            {
                throw new InvalidOperationException(
                    "Designated legacy workspace owner matched multiple accounts. Specify a unique OwnerUserId.");
            }

            var owner = matches[0];
            if (options.RequireConfirmedEmail && !owner.EmailConfirmed)
            {
                throw new InvalidOperationException(
                    $"Designated legacy owner '{owner.Email}' does not have a confirmed email address.");
            }

            if (owner.LockoutEnabled &&
                !string.IsNullOrWhiteSpace(owner.LockoutEnd) &&
                DateTimeOffset.TryParse(owner.LockoutEnd, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var lockoutEndDto) &&
                lockoutEndDto > DateTimeOffset.UtcNow)
            {
                throw new InvalidOperationException(
                    $"Designated legacy owner '{owner.Email}' is currently locked out.");
            }

            return (owner.Id, owner.Email);
        }
        finally
        {
            if (openedHere)
            {
                await connection.CloseAsync();
            }
        }
    }

    private static async Task VerifyMigrationIntegrityAsync(
        TodoDbContext dbContext,
        string expectedOwnerId,
        WorkspaceDataCounts preCounts,
        WorkspaceDataCounts postCounts,
        CancellationToken cancellationToken)
    {
        if (preCounts != postCounts)
        {
            throw new InvalidOperationException(
                $"Legacy workspace migration count mismatch. Pre={preCounts}, Post={postCounts}.");
        }

        var connection = dbContext.Database.GetDbConnection();
        var openedHere = connection.State != System.Data.ConnectionState.Open;
        if (openedHere)
        {
            await connection.OpenAsync(cancellationToken);
        }

        try
        {
            var invalidOwnershipCount = await ExecuteScalarIntAsync(
                connection,
                """
                SELECT
                    (SELECT COUNT(*) FROM Todos WHERE UserId IS NULL OR UserId = '' OR UserId <> $ownerId) +
                    (SELECT COUNT(*) FROM Categories WHERE UserId IS NULL OR UserId = '' OR UserId <> $ownerId) +
                    (SELECT COUNT(*) FROM Tags WHERE UserId IS NULL OR UserId = '' OR UserId <> $ownerId);
                """,
                cancellationToken,
                ("$ownerId", expectedOwnerId));

            if (invalidOwnershipCount != 0)
            {
                throw new InvalidOperationException(
                    $"Legacy workspace ownership verification failed: {invalidOwnershipCount} row(s) are unowned or assigned to an unexpected user.");
            }

            var brokenRelationCount = await ExecuteScalarIntAsync(
                connection,
                """
                SELECT
                    (SELECT COUNT(*) FROM Subtasks s LEFT JOIN Todos t ON t.Id = s.TodoId WHERE t.Id IS NULL) +
                    (SELECT COUNT(*) FROM TodoTags tt LEFT JOIN Todos t ON t.Id = tt.TodoId LEFT JOIN Tags g ON g.Id = tt.TagId WHERE t.Id IS NULL OR g.Id IS NULL OR t.UserId <> g.UserId) +
                    (SELECT COUNT(*) FROM Todos t INNER JOIN Categories c ON c.Id = t.CategoryId WHERE t.UserId <> c.UserId);
                """,
                cancellationToken);

            if (brokenRelationCount != 0)
            {
                throw new InvalidOperationException(
                    $"Legacy workspace relational verification failed: {brokenRelationCount} orphaned or cross-owner link(s) detected.");
            }
        }
        finally
        {
            if (openedHere)
            {
                await connection.CloseAsync();
            }
        }
    }

    private static async Task<WorkspaceDataCounts> ReadCountsFromContextAsync(
        TodoDbContext dbContext,
        CancellationToken cancellationToken)
    {
        var connection = dbContext.Database.GetDbConnection();
        var openedHere = connection.State != System.Data.ConnectionState.Open;
        if (openedHere)
        {
            await connection.OpenAsync(cancellationToken);
        }

        try
        {
            return await ReadWorkspaceCountsAsync(connection, cancellationToken);
        }
        finally
        {
            if (openedHere)
            {
                await connection.CloseAsync();
            }
        }
    }

    private static async Task<WorkspaceDataCounts> ReadWorkspaceCountsAsync(
        System.Data.Common.DbConnection connection,
        CancellationToken cancellationToken)
    {
        var todosCount = await TableExistsAsync(connection, "Todos", cancellationToken)
            ? await ExecuteScalarIntAsync(connection, "SELECT COUNT(*) FROM Todos;", cancellationToken)
            : 0;
        var categoriesCount = await TableExistsAsync(connection, "Categories", cancellationToken)
            ? await ExecuteScalarIntAsync(connection, "SELECT COUNT(*) FROM Categories;", cancellationToken)
            : 0;
        var tagsCount = await TableExistsAsync(connection, "Tags", cancellationToken)
            ? await ExecuteScalarIntAsync(connection, "SELECT COUNT(*) FROM Tags;", cancellationToken)
            : 0;
        var subtasksCount = await TableExistsAsync(connection, "Subtasks", cancellationToken)
            ? await ExecuteScalarIntAsync(connection, "SELECT COUNT(*) FROM Subtasks;", cancellationToken)
            : 0;
        var todoTagsCount = await TableExistsAsync(connection, "TodoTags", cancellationToken)
            ? await ExecuteScalarIntAsync(connection, "SELECT COUNT(*) FROM TodoTags;", cancellationToken)
            : 0;
        var todosWithCategoryCount = await ColumnExistsAsync(connection, "Todos", "CategoryId", cancellationToken)
            ? await ExecuteScalarIntAsync(connection, "SELECT COUNT(*) FROM Todos WHERE CategoryId IS NOT NULL;", cancellationToken)
            : 0;

        return new WorkspaceDataCounts(
            todosCount,
            categoriesCount,
            tagsCount,
            subtasksCount,
            todoTagsCount,
            todosWithCategoryCount);
    }

    private static async Task<bool> TableExistsAsync(
        System.Data.Common.DbConnection connection,
        string tableName,
        CancellationToken cancellationToken)
    {
        var count = await ExecuteScalarIntAsync(
            connection,
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $name;",
            cancellationToken,
            ("$name", tableName));
        return count == 1;
    }

    private static async Task<bool> ColumnExistsAsync(
        System.Data.Common.DbConnection connection,
        string tableName,
        string columnName,
        CancellationToken cancellationToken)
    {
        if (!await TableExistsAsync(connection, tableName, cancellationToken))
        {
            return false;
        }

        await using var cmd = connection.CreateCommand();
        cmd.CommandText = $"PRAGMA table_info('{tableName.Replace("'", "''", StringComparison.Ordinal)}');";
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            if (string.Equals(reader.GetString(1), columnName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static async Task<int> ExecuteScalarIntAsync(
        System.Data.Common.DbConnection connection,
        string sql,
        CancellationToken cancellationToken,
        params (string Name, object Value)[] parameters)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            AddParameter(cmd, name, value);
        }

        var result = await cmd.ExecuteScalarAsync(cancellationToken);
        return Convert.ToInt32(result, CultureInfo.InvariantCulture);
    }

    private static void AddParameter(System.Data.Common.DbCommand cmd, string name, object value)
    {
        var param = cmd.CreateParameter();
        param.ParameterName = name;
        param.Value = value;
        cmd.Parameters.Add(param);
    }

    private static bool TryGetDatabaseFilePath(string? connectionString, out string fullPath)
    {
        fullPath = string.Empty;
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return false;
        }

        var builder = new SqliteConnectionStringBuilder(connectionString);
        var dataSource = builder.DataSource?.Trim();
        if (string.IsNullOrWhiteSpace(dataSource)
            || builder.Mode == SqliteOpenMode.Memory
            || string.Equals(dataSource, ":memory:", StringComparison.OrdinalIgnoreCase)
            || dataSource.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        fullPath = Path.GetFullPath(dataSource);
        return true;
    }
}
