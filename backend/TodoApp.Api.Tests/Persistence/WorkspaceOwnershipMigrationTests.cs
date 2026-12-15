using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using TodoApp.Api.Contracts;
using TodoApp.Api.Persistence;
using Xunit;

namespace TodoApp.Api.Tests.Persistence;

/// <summary>
/// Migration, fail-closed safety, backup, and rollback/recovery tests for migrating legacy
/// V2 SQLite workspace data to an explicitly designated verified owner.
/// </summary>
public sealed class WorkspaceOwnershipMigrationTests : IDisposable
{
    private const string AddStatusMigrationId = "20261213121000_AddTodoStatus";
    private const string AddIdentityAndRefreshTokensMigrationId = "20261215120000_AddIdentityAndRefreshTokens";
    private const string AddWorkspaceOwnershipMigrationId = "20261215140000_AddWorkspaceOwnership";
    private static readonly JsonSerializerOptions JsonOptions = TodoJsonOptions.CreateDefault();
    private readonly string _tempDirectory;

    public WorkspaceOwnershipMigrationTests()
    {
        _tempDirectory = Path.Combine(
            Path.GetTempPath(),
            $"todoapp-ownership-migration-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDirectory);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_tempDirectory))
        {
            try
            {
                Directory.Delete(_tempDirectory, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    [Fact]
    public async Task LegacyMigration_FailsClosed_WhenNoOwnerIsDesignated_EvenIfUsersExist()
    {
        var dbPath = Path.Combine(_tempDirectory, "fail-closed-no-owner.db");
        var connectionString = $"Data Source={dbPath}";

        await SeedLegacyV2DatabaseAsync(connectionString);

        // Apply Identity migration and register a "first user" to prove first-registrant is NEVER auto-assigned
        await using (var identityDb = CreateDbContext(connectionString))
        {
            await identityDb.GetService<IMigrator>().MigrateAsync(AddIdentityAndRefreshTokensMigrationId);
            await TestAuthHelper.SeedUserAsync(identityDb, "first-registrant@example.com");
        }

        // 1. Direct EF MigrateAsync without designated owner fails closed
        await using (var db = CreateDbContext(connectionString))
        {
            await Assert.ThrowsAnyAsync<Exception>(() => db.Database.MigrateAsync());
            Assert.DoesNotContain(
                AddWorkspaceOwnershipMigrationId,
                await db.Database.GetAppliedMigrationsAsync());
        }

        // 2. LegacyWorkspaceMigrationService without owner designation fails closed
        await using (var db = CreateDbContext(connectionString))
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                LegacyWorkspaceMigrationService.MigrateAsync(
                    db,
                    new LegacyWorkspaceMigrationOptions()));
            Assert.Contains("no designated owner", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        // 3. Host startup AutoMigrate fails closed when legacy data exists without configured owner
        Assert.ThrowsAny<InvalidOperationException>(() =>
        {
            using var host = new MigrationHostFactory(connectionString, legacyOwnerEmail: null);
            using var _ = host.CreateClient();
        });

        // Verify original legacy V2 rows remain intact
        await VerifyLegacyPreMigrationRowsAsync(connectionString);
    }

    [Fact]
    public async Task LegacyMigration_FailsClosedAndRestoresBackup_WhenDesignatedOwnerIsInvalidOrUnverified()
    {
        var dbPath = Path.Combine(_tempDirectory, "fail-closed-invalid-owner.db");
        var connectionString = $"Data Source={dbPath}";
        var backupPath = Path.Combine(_tempDirectory, "backups", "invalid-owner.bak");

        await SeedLegacyV2DatabaseAsync(connectionString);

        await using (var identityDb = CreateDbContext(connectionString))
        {
            await identityDb.GetService<IMigrator>().MigrateAsync(AddIdentityAndRefreshTokensMigrationId);
            await TestAuthHelper.SeedUserAsync(identityDb, "unconfirmed@example.com", emailConfirmed: false);
        }

        // 1. Non-existent owner fails closed
        await using (var db = CreateDbContext(connectionString))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                LegacyWorkspaceMigrationService.MigrateAsync(
                    db,
                    new LegacyWorkspaceMigrationOptions
                    {
                        OwnerEmail = "missing@example.com",
                        BackupFilePath = backupPath
                    }));
        }

        Assert.True(File.Exists(backupPath));

        // 2. Unconfirmed email fails closed when RequireConfirmedEmail = true
        await using (var db = CreateDbContext(connectionString))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                LegacyWorkspaceMigrationService.MigrateAsync(
                    db,
                    new LegacyWorkspaceMigrationOptions
                    {
                        OwnerEmail = "unconfirmed@example.com",
                        RequireConfirmedEmail = true,
                        BackupFilePath = backupPath
                    }));

            Assert.DoesNotContain(
                AddWorkspaceOwnershipMigrationId,
                await db.Database.GetAppliedMigrationsAsync());
        }

        await VerifyLegacyPreMigrationRowsAsync(connectionString);
    }

    [Fact]
    public async Task LegacyMigration_PreservesAllRowsIdsAndRelationships_UnderDesignatedOwnerOnly()
    {
        var dbPath = Path.Combine(_tempDirectory, "valid-legacy-migration.db");
        var connectionString = $"Data Source={dbPath}";
        var backupPath = Path.Combine(_tempDirectory, "backups", "valid-legacy.bak");

        await SeedLegacyV2DatabaseAsync(connectionString);

        string firstRegistrantId;
        string designatedOwnerId;
        const string designatedEmail = "designated-owner@example.com";

        await using (var identityDb = CreateDbContext(connectionString))
        {
            await identityDb.GetService<IMigrator>().MigrateAsync(AddIdentityAndRefreshTokensMigrationId);
            var firstUser = await TestAuthHelper.SeedUserAsync(identityDb, "first-registrant@example.com");
            var designatedOwner = await TestAuthHelper.SeedUserAsync(identityDb, designatedEmail);
            firstRegistrantId = firstUser.Id;
            designatedOwnerId = designatedOwner.Id;
        }

        LegacyWorkspaceMigrationResult result;
        await using (var migrationDb = CreateDbContext(connectionString))
        {
            result = await LegacyWorkspaceMigrationService.MigrateAsync(
                migrationDb,
                new LegacyWorkspaceMigrationOptions
                {
                    OwnerEmail = designatedEmail,
                    BackupFilePath = backupPath
                });
        }

        Assert.True(result.LegacyDataMigrated);
        Assert.Equal(backupPath, result.BackupFilePath);
        Assert.True(File.Exists(backupPath));
        Assert.Equal(designatedOwnerId, result.DesignatedOwnerUserId);
        Assert.Equal(designatedEmail, result.DesignatedOwnerEmail);
        Assert.Equal(result.PreMigrationCounts, result.PostMigrationCounts);
        Assert.Equal(3, result.PostMigrationCounts.TodosCount);
        Assert.Equal(2, result.PostMigrationCounts.CategoriesCount);
        Assert.Equal(2, result.PostMigrationCounts.TagsCount);
        Assert.Equal(2, result.PostMigrationCounts.SubtasksCount);
        Assert.Equal(2, result.PostMigrationCounts.TodoTagsCount);
        Assert.Equal(2, result.PostMigrationCounts.TodosWithCategoryCount);

        // Verify all IDs, fields, ownership, and relations in migrated DB
        await using (var verifyDb = CreateDbContext(connectionString))
        {
            Assert.Empty(await verifyDb.Database.GetPendingMigrationsAsync());

            var todos = await verifyDb.Todos
                .AsNoTracking()
                .Include(t => t.Category)
                .Include(t => t.Subtasks)
                .Include(t => t.TodoTags)
                .ThenInclude(tt => tt.Tag)
                .OrderBy(t => t.Id)
                .ToListAsync();

            Assert.Equal(3, todos.Count);
            Assert.All(todos, t => Assert.Equal(designatedOwnerId, t.UserId));
            Assert.DoesNotContain(todos, t => t.UserId == firstRegistrantId);

            Assert.Equal(10, todos[0].Id);
            Assert.Equal("Legacy Work Task", todos[0].Title);
            Assert.Equal(TodoPriority.High, todos[0].Priority);
            Assert.Equal(TodoStatus.InProgress, todos[0].Status);
            Assert.False(todos[0].IsCompleted);
            Assert.Equal(100, todos[0].CategoryId);
            Assert.Equal("Work", todos[0].Category?.Name);
            Assert.Equal(2, todos[0].Subtasks.Count);
            Assert.Equal(2, todos[0].TodoTags.Count);

            Assert.Equal(11, todos[1].Id);
            Assert.Equal("Legacy Done Task", todos[1].Title);
            Assert.Equal(TodoPriority.Low, todos[1].Priority);
            Assert.Equal(TodoStatus.Done, todos[1].Status);
            Assert.True(todos[1].IsCompleted);
            Assert.Equal(101, todos[1].CategoryId);

            Assert.Equal(12, todos[2].Id);
            Assert.Null(todos[2].CategoryId);
        }

        // Verify API behavior with an authenticated session for a NEW user (must start empty!)
        // and verify backup file itself still contains the pre-migration V2 snapshot
        await using (var backupConn = new SqliteConnection($"Data Source={backupPath};Mode=ReadOnly"))
        {
            await backupConn.OpenAsync();
            await using var cmd = backupConn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM Todos;";
            var backupTodoCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            Assert.Equal(3, backupTodoCount);
        }

        using var host = new MigrationHostFactory(connectionString, legacyOwnerEmail: null);
        using var intruder = await TestAuthHelper.CreateAuthenticatedSessionAsync(host, "intruder@example.com");
        var intruderList = await intruder.Client.GetFromJsonAsync<TodoListResponse>(TodoApiRoutes.Todos, JsonOptions);
        Assert.NotNull(intruderList);
        Assert.Empty(intruderList.Items);
    }

    [Fact]
    public async Task HostStartupAutoMigrate_WithExplicitLegacyOwnerEmail_MigratesAndExposesDataOnlyToDesignatedOwner()
    {
        var dbPath = Path.Combine(_tempDirectory, "host-automigrate-legacy.db");
        var connectionString = $"Data Source={dbPath}";
        const string firstEmail = "first-user@example.com";
        const string designatedEmail = "owner@example.com";

        await SeedLegacyV2DatabaseAsync(connectionString);

        // Upgrade to Identity schema and create real password-authenticated users via Identity
        await using (var identityDb = CreateDbContext(connectionString))
        {
            await identityDb.GetService<IMigrator>().MigrateAsync(AddIdentityAndRefreshTokensMigrationId);
            var hasher = new Microsoft.AspNetCore.Identity.PasswordHasher<TodoApp.Api.Entities.ApplicationUser>();
            var firstUser = await TestAuthHelper.SeedUserAsync(identityDb, firstEmail);
            firstUser.PasswordHash = hasher.HashPassword(firstUser, "Password123!");
            var designatedUser = await TestAuthHelper.SeedUserAsync(identityDb, designatedEmail);
            designatedUser.PasswordHash = hasher.HashPassword(designatedUser, "Password123!");
            await identityDb.SaveChangesAsync();
        }

        // Host startup with Persistence:LegacyOwnerEmail configured migrates automatically
        using var host = new MigrationHostFactory(connectionString, designatedEmail);
        using var ownerSession = await TestAuthHelper.LoginAuthenticatedSessionAsync(host, designatedEmail);
        using var firstUserSession = await TestAuthHelper.LoginAuthenticatedSessionAsync(host, firstEmail);

        var ownerTodos = await ownerSession.Client.GetFromJsonAsync<TodoListResponse>(TodoApiRoutes.Todos, JsonOptions);
        Assert.NotNull(ownerTodos);
        Assert.Equal(3, ownerTodos.TotalCount);

        var ownerStats = await ownerSession.Client.GetFromJsonAsync<TodoStatisticsDto>(TodoApiRoutes.Statistics, JsonOptions);
        Assert.NotNull(ownerStats);
        Assert.Equal(3, ownerStats.TotalCount);
        Assert.Equal(1, ownerStats.CompletedCount);

        var firstUserTodos = await firstUserSession.Client.GetFromJsonAsync<TodoListResponse>(TodoApiRoutes.Todos, JsonOptions);
        Assert.NotNull(firstUserTodos);
        Assert.Equal(0, firstUserTodos.TotalCount);
        Assert.Empty(firstUserTodos.Items);
    }

    [Fact]
    public async Task BackupAndRestore_RecoversOriginalPreMigrationDatabaseAfterFailure()
    {
        var dbPath = Path.Combine(_tempDirectory, "rollback-recovery.db");
        var connectionString = $"Data Source={dbPath}";
        var backupPath = Path.Combine(_tempDirectory, "backups", "recovery.bak");

        await SeedLegacyV2DatabaseAsync(connectionString);
        var createdBackupPath = await LegacyWorkspaceMigrationService.CreateBackupAsync(connectionString, backupPath);
        Assert.Equal(backupPath, createdBackupPath);
        Assert.True(File.Exists(backupPath));

        // Simulate failed/corrupted schema state by applying Identity migration & deleting legacy rows
        await using (var db = CreateDbContext(connectionString))
        {
            await db.GetService<IMigrator>().MigrateAsync(AddIdentityAndRefreshTokensMigrationId);
            await db.Database.ExecuteSqlRawAsync("DELETE FROM TodoTags; DELETE FROM Subtasks; DELETE FROM Todos;");
        }

        // Restore from backup
        await LegacyWorkspaceMigrationService.RestoreBackupAsync(backupPath, connectionString);

        // Verify restored database matches original V2 state and pending migrations
        await VerifyLegacyPreMigrationRowsAsync(connectionString);

        await using (var restoredDb = CreateDbContext(connectionString))
        {
            var applied = (await restoredDb.Database.GetAppliedMigrationsAsync()).ToList();
            Assert.Contains(AddStatusMigrationId, applied);
            Assert.DoesNotContain(AddIdentityAndRefreshTokensMigrationId, applied);
            Assert.DoesNotContain(AddWorkspaceOwnershipMigrationId, applied);
        }
    }

    private async Task SeedLegacyV2DatabaseAsync(string connectionString)
    {
        await using var v2Context = CreateDbContext(connectionString);
        await v2Context.GetService<IMigrator>().MigrateAsync(AddStatusMigrationId);

        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO Categories (Id, Name, Color) VALUES
              (100, 'Work', '#2563eb'),
              (101, 'Personal', '#10b981');
            INSERT INTO Tags (Id, Name, Color) VALUES
              (200, 'Urgent', '#dc2626'),
              (201, 'Q4', '#f59e0b');
            INSERT INTO Todos (Id, Title, Description, IsCompleted, CreatedAt, Deadline, Priority, Status, CategoryId) VALUES
              (10, 'Legacy Work Task', 'Important legacy work', 0, '2026-12-10 09:00:00', '2026-12-20 17:00:00', 2, 1, 100),
              (11, 'Legacy Done Task', 'Already finished', 1, '2026-12-11 10:00:00', NULL, 0, 2, 101),
              (12, 'Legacy Uncategorized', '', 0, '2026-12-12 11:00:00', NULL, 1, 0, NULL);
            INSERT INTO Subtasks (Id, TodoId, Title, IsCompleted) VALUES
              (300, 10, 'Legacy Subtask 1', 1),
              (301, 10, 'Legacy Subtask 2', 0);
            INSERT INTO TodoTags (TodoId, TagId) VALUES
              (10, 200),
              (10, 201);
            """;
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task VerifyLegacyPreMigrationRowsAsync(string connectionString)
    {
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync();

        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT
                (SELECT COUNT(*) FROM Todos),
                (SELECT COUNT(*) FROM Categories),
                (SELECT COUNT(*) FROM Tags),
                (SELECT COUNT(*) FROM Subtasks),
                (SELECT COUNT(*) FROM TodoTags);
            """;

        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(3, reader.GetInt32(0));
        Assert.Equal(2, reader.GetInt32(1));
        Assert.Equal(2, reader.GetInt32(2));
        Assert.Equal(2, reader.GetInt32(3));
        Assert.Equal(2, reader.GetInt32(4));
    }

    private static TodoDbContext CreateDbContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<TodoDbContext>()
            .UseSqlite(
                connectionString,
                sqliteOptions => sqliteOptions.MigrationsAssembly(typeof(TodoDbContext).Assembly.GetName().Name))
            .Options;

        return new TodoDbContext(options);
    }

    private sealed class MigrationHostFactory : WebApplicationFactory<Program>
    {
        private readonly string _connectionString;
        private readonly string? _legacyOwnerEmail;

        public MigrationHostFactory(string connectionString, string? legacyOwnerEmail)
        {
            _connectionString = connectionString;
            _legacyOwnerEmail = legacyOwnerEmail;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                var values = new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = _connectionString,
                    ["Persistence:AutoMigrate"] = "true"
                };

                if (_legacyOwnerEmail is not null)
                {
                    values["Persistence:LegacyOwnerEmail"] = _legacyOwnerEmail;
                }

                config.AddInMemoryCollection(values);
            });
        }
    }
}
