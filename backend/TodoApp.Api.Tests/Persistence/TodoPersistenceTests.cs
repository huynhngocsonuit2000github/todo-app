using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TodoApp.Api.Contracts;
using TodoApp.Api.Entities;
using TodoApp.Api.Persistence;
using Xunit;

namespace TodoApp.Api.Tests.Persistence;

/// <summary>
/// Migration, schema, and SQLite persistence tests for <see cref="TodoDbContext"/>.
/// </summary>
public sealed class TodoPersistenceTests : IDisposable
{
    private const string InitialMigrationId = "20261213072000_InitialCreate";
    private const string AddPriorityMigrationId = "20261213120000_AddTodoPriority";
    private const string AddCategoriesAndTagsMigrationId = "20261213120500_AddCategoriesAndTags";
    private const string AddStatusMigrationId = "20261213121000_AddTodoStatus";
    private const string AddIdentityAndRefreshTokensMigrationId = "20261215120000_AddIdentityAndRefreshTokens";
    private const string AddWorkspaceOwnershipMigrationId = "20261215140000_AddWorkspaceOwnership";
    private const string AddUserProfileFieldsMigrationId = "20261215150000_AddUserProfileFields";
    private readonly string _tempDirectory;

    public TodoPersistenceTests()
    {
        _tempDirectory = Path.Combine(
            Path.GetTempPath(),
            $"todoapp-persistence-tests-{Guid.NewGuid():N}");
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
                // Best-effort cleanup for temporary test database files.
            }
        }
    }

    [Fact]
    public async Task InitialMigration_AppliesCleanlyAndCreatesExpectedTodosSchema()
    {
        var dbPath = Path.Combine(_tempDirectory, "nested", "schema-check.db");
        var connectionString = $"Data Source={dbPath}";
        SqliteConnectionHelper.EnsureDatabaseDirectoryExists(connectionString);

        await using var dbContext = CreateDbContext(connectionString);
        await dbContext.Database.MigrateAsync();

        var appliedMigrations = (await dbContext.Database.GetAppliedMigrationsAsync()).ToList();
        var pendingMigrations = (await dbContext.Database.GetPendingMigrationsAsync()).ToList();

        Assert.Contains(InitialMigrationId, appliedMigrations);
        Assert.Contains(AddPriorityMigrationId, appliedMigrations);
        Assert.Contains(AddCategoriesAndTagsMigrationId, appliedMigrations);
        Assert.Contains(AddStatusMigrationId, appliedMigrations);
        Assert.Contains(AddIdentityAndRefreshTokensMigrationId, appliedMigrations);
        Assert.Contains(AddWorkspaceOwnershipMigrationId, appliedMigrations);
        Assert.Contains(AddUserProfileFieldsMigrationId, appliedMigrations);
        Assert.Empty(pendingMigrations);
        Assert.True(File.Exists(dbPath));

        var columns = await GetTableColumnsAsync(connectionString, "Todos");
        Assert.Equal(10, columns.Count);
        AssertColumn(columns, "Id", "INTEGER", notNull: true, isPrimaryKey: true);
        AssertColumn(columns, "Title", "TEXT", notNull: true, isPrimaryKey: false);
        AssertColumn(columns, "Description", "TEXT", notNull: true, isPrimaryKey: false);
        AssertColumn(columns, "IsCompleted", "INTEGER", notNull: true, isPrimaryKey: false);
        AssertColumn(columns, "CreatedAt", "TEXT", notNull: true, isPrimaryKey: false);
        AssertColumn(columns, "Deadline", "TEXT", notNull: false, isPrimaryKey: false);
        AssertColumn(columns, "Priority", "INTEGER", notNull: true, isPrimaryKey: false);
        AssertColumn(columns, "Status", "INTEGER", notNull: true, isPrimaryKey: false);
        AssertColumn(columns, "CategoryId", "INTEGER", notNull: false, isPrimaryKey: false);
        AssertColumn(columns, "UserId", "TEXT", notNull: true, isPrimaryKey: false);

        var indexes = await GetTableIndexesAsync(connectionString, "Todos");
        Assert.Contains("IX_Todos_CreatedAt", indexes);
        Assert.Contains("IX_Todos_Deadline", indexes);
        Assert.Contains("IX_Todos_IsCompleted", indexes);
        Assert.Contains("IX_Todos_Priority", indexes);
        Assert.Contains("IX_Todos_Status", indexes);
        Assert.Contains("IX_Todos_CategoryId", indexes);
        Assert.Contains("IX_Todos_UserId", indexes);

        var categoryColumns = await GetTableColumnsAsync(connectionString, "Categories");
        AssertColumn(categoryColumns, "UserId", "TEXT", notNull: true, isPrimaryKey: false);
        var categoryIndexes = await GetTableIndexesAsync(connectionString, "Categories");
        Assert.Contains("IX_Categories_UserId", categoryIndexes);
        Assert.Contains("IX_Categories_UserId_Name", categoryIndexes);

        var tagColumns = await GetTableColumnsAsync(connectionString, "Tags");
        AssertColumn(tagColumns, "UserId", "TEXT", notNull: true, isPrimaryKey: false);
        var tagIndexes = await GetTableIndexesAsync(connectionString, "Tags");
        Assert.Contains("IX_Tags_UserId", tagIndexes);
        Assert.Contains("IX_Tags_UserId_Name", tagIndexes);

        Assert.True(await TableExistsAsync(connectionString, "Categories"));
        Assert.True(await TableExistsAsync(connectionString, "Tags"));
        Assert.True(await TableExistsAsync(connectionString, "TodoTags"));
        Assert.True(await TableExistsAsync(connectionString, "AspNetUsers"));
        Assert.True(await TableExistsAsync(connectionString, "AspNetRoles"));
        Assert.True(await TableExistsAsync(connectionString, "RefreshTokens"));

        var userColumns = await GetTableColumnsAsync(connectionString, "AspNetUsers");
        AssertColumn(userColumns, "DisplayName", "TEXT", notNull: true, isPrimaryKey: false);
    }

    [Fact]
    public async Task AddTodoPriorityMigration_PreservesExistingV1RecordsAndDefaultsPriorityToMedium()
    {
        var dbPath = Path.Combine(_tempDirectory, "v1-to-priority-migration.db");
        var connectionString = $"Data Source={dbPath}";

        await using (var v1Context = CreateDbContext(connectionString))
        {
            var migrator = v1Context.GetService<IMigrator>();
            await migrator.MigrateAsync(InitialMigrationId);

            await using var connection = new SqliteConnection(connectionString);
            await connection.OpenAsync();
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = """
                INSERT INTO Todos (Title, Description, IsCompleted, CreatedAt, Deadline)
                VALUES
                  ('Legacy active task', 'Created under V1 schema', 0, '2026-12-10 08:00:00', '2026-12-20 18:00:00'),
                  ('Legacy completed task', 'No deadline in V1', 1, '2026-12-11 09:30:00', NULL);
                """;
            await cmd.ExecuteNonQueryAsync();
        }

        string designatedOwnerId;
        await using (var identityContext = CreateDbContext(connectionString))
        {
            var migrator = identityContext.GetService<IMigrator>();
            await migrator.MigrateAsync(AddIdentityAndRefreshTokensMigrationId);
            var owner = await TestAuthHelper.SeedUserAsync(identityContext, "v1-owner@example.com");
            designatedOwnerId = owner.Id;
        }

        await using (var v2Context = CreateDbContext(connectionString))
        {
            await LegacyWorkspaceMigrationService.MigrateAsync(
                v2Context,
                new LegacyWorkspaceMigrationOptions { OwnerUserId = designatedOwnerId });

            var migrated = await v2Context.Todos
                .AsNoTracking()
                .OrderBy(todo => todo.Id)
                .ToListAsync();

            Assert.Equal(2, migrated.Count);

            Assert.Equal("Legacy active task", migrated[0].Title);
            Assert.Equal("Created under V1 schema", migrated[0].Description);
            Assert.False(migrated[0].IsCompleted);
            Assert.Equal(TodoPriority.Medium, migrated[0].Priority);
            Assert.Null(migrated[0].CategoryId);
            Assert.NotNull(migrated[0].Deadline);
            Assert.Equal(designatedOwnerId, migrated[0].UserId);

            Assert.Equal("Legacy completed task", migrated[1].Title);
            Assert.Equal("No deadline in V1", migrated[1].Description);
            Assert.True(migrated[1].IsCompleted);
            Assert.Equal(TodoPriority.Medium, migrated[1].Priority);
            Assert.Null(migrated[1].CategoryId);
            Assert.Null(migrated[1].Deadline);
            Assert.Equal(designatedOwnerId, migrated[1].UserId);

            v2Context.Todos.AddRange(
                new Todo
                {
                    Title = "Low priority item",
                    Description = string.Empty,
                    IsCompleted = false,
                    CreatedAt = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc),
                    Priority = TodoPriority.Low,
                    UserId = designatedOwnerId
                },
                new Todo
                {
                    Title = "High priority item",
                    Description = string.Empty,
                    IsCompleted = false,
                    CreatedAt = new DateTime(2026, 12, 13, 12, 5, 0, DateTimeKind.Utc),
                    Priority = TodoPriority.High,
                    UserId = designatedOwnerId
                });
            await v2Context.SaveChangesAsync();
        }

        await using var readerContext = CreateDbContext(connectionString);
        var allTodos = await readerContext.Todos
            .AsNoTracking()
            .OrderBy(todo => todo.Id)
            .ToListAsync();

        Assert.Equal(4, allTodos.Count);
        Assert.Equal(TodoPriority.Medium, allTodos[0].Priority);
        Assert.Equal(TodoStatus.Todo, allTodos[0].Status);
        Assert.Equal(TodoPriority.Medium, allTodos[1].Priority);
        Assert.Equal(TodoStatus.Done, allTodos[1].Status);
        Assert.Equal(TodoPriority.Low, allTodos[2].Priority);
        Assert.Equal(TodoPriority.High, allTodos[3].Priority);
    }

    [Fact]
    public async Task InitialMigration_SupportsRollbackAndReapply()
    {
        var dbPath = Path.Combine(_tempDirectory, "rollback-check.db");
        var connectionString = $"Data Source={dbPath}";

        await using var dbContext = CreateDbContext(connectionString);
        await dbContext.Database.MigrateAsync();
        Assert.True(await TableExistsAsync(connectionString, "Todos"));

        var migrator = dbContext.GetService<IMigrator>();
        await migrator.MigrateAsync("0");
        Assert.False(await TableExistsAsync(connectionString, "Todos"));
        Assert.False(await TableExistsAsync(connectionString, "Categories"));
        Assert.False(await TableExistsAsync(connectionString, "Tags"));
        Assert.False(await TableExistsAsync(connectionString, "TodoTags"));
        Assert.False(await TableExistsAsync(connectionString, "AspNetUsers"));
        Assert.False(await TableExistsAsync(connectionString, "RefreshTokens"));

        await migrator.MigrateAsync();
        Assert.True(await TableExistsAsync(connectionString, "Todos"));
        Assert.True(await TableExistsAsync(connectionString, "Categories"));
        Assert.True(await TableExistsAsync(connectionString, "Tags"));
        Assert.True(await TableExistsAsync(connectionString, "TodoTags"));
        Assert.True(await TableExistsAsync(connectionString, "AspNetUsers"));
        Assert.True(await TableExistsAsync(connectionString, "RefreshTokens"));
        Assert.Contains(InitialMigrationId, await dbContext.Database.GetAppliedMigrationsAsync());
        Assert.Contains(AddPriorityMigrationId, await dbContext.Database.GetAppliedMigrationsAsync());
        Assert.Contains(AddCategoriesAndTagsMigrationId, await dbContext.Database.GetAppliedMigrationsAsync());
        Assert.Contains(AddIdentityAndRefreshTokensMigrationId, await dbContext.Database.GetAppliedMigrationsAsync());
        Assert.Contains(AddWorkspaceOwnershipMigrationId, await dbContext.Database.GetAppliedMigrationsAsync());
        Assert.Contains(AddUserProfileFieldsMigrationId, await dbContext.Database.GetAppliedMigrationsAsync());
    }

    [Fact]
    public async Task AddIdentityAndRefreshTokensMigration_PreservesExistingV2DataAndRelationships()
    {
        var dbPath = Path.Combine(_tempDirectory, "v2-to-auth-migration.db");
        var connectionString = $"Data Source={dbPath}";

        await using (var v2Context = CreateDbContext(connectionString))
        {
            var migrator = v2Context.GetService<IMigrator>();
            await migrator.MigrateAsync(AddStatusMigrationId);

            await using var connection = new SqliteConnection(connectionString);
            await connection.OpenAsync();
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = """
                INSERT INTO Categories (Name, Color) VALUES ('Work', '#2563eb');
                INSERT INTO Tags (Name, Color) VALUES ('Urgent', '#dc2626');
                INSERT INTO Todos (Title, Description, IsCompleted, CreatedAt, Deadline, Priority, Status, CategoryId)
                VALUES ('Existing V2 Todo', 'Keep intact', 0, '2026-12-13 10:00:00', NULL, 2, 1, 1);
                INSERT INTO Subtasks (TodoId, Title, IsCompleted) VALUES (1, 'Preserve subtask', 1);
                INSERT INTO TodoTags (TodoId, TagId) VALUES (1, 1);
                """;
            await cmd.ExecuteNonQueryAsync();
        }

        await using var authContext = CreateDbContext(connectionString);
        var authMigrator = authContext.GetService<IMigrator>();
        await authMigrator.MigrateAsync(AddIdentityAndRefreshTokensMigrationId);

        Assert.True(await TableExistsAsync(connectionString, "AspNetUsers"));
        Assert.True(await TableExistsAsync(connectionString, "RefreshTokens"));

        var owner = await TestAuthHelper.SeedUserAsync(authContext, "legacy-owner@example.com");
        var result = await LegacyWorkspaceMigrationService.MigrateAsync(
            authContext,
            new LegacyWorkspaceMigrationOptions { OwnerEmail = owner.Email });

        Assert.True(result.LegacyDataMigrated);
        Assert.Equal(owner.Id, result.DesignatedOwnerUserId);

        var migratedTodo = await authContext.Todos
            .AsNoTracking()
            .Include(t => t.Category)
            .Include(t => t.Subtasks)
            .Include(t => t.TodoTags)
            .ThenInclude(tt => tt.Tag)
            .SingleAsync();

        Assert.Equal("Existing V2 Todo", migratedTodo.Title);
        Assert.Equal(owner.Id, migratedTodo.UserId);
        Assert.Equal("Work", migratedTodo.Category?.Name);
        Assert.Equal(owner.Id, migratedTodo.Category?.UserId);
        Assert.Single(migratedTodo.Subtasks);
        Assert.Equal("Preserve subtask", migratedTodo.Subtasks.First().Title);
        Assert.Single(migratedTodo.TodoTags);
        Assert.Equal("Urgent", migratedTodo.TodoTags.First().Tag.Name);
        Assert.Equal(owner.Id, migratedTodo.TodoTags.First().Tag.UserId);
    }

    [Fact]
    public async Task AddUserProfileFieldsMigration_PreservesExistingUsersAndDefaultsDisplayName()
    {
        var dbPath = Path.Combine(_tempDirectory, "auth-to-profile-migration.db");
        var connectionString = $"Data Source={dbPath}";

        await using (var preProfileContext = CreateDbContext(connectionString))
        {
            var migrator = preProfileContext.GetService<IMigrator>();
            await migrator.MigrateAsync(AddIdentityAndRefreshTokensMigrationId);

            await using var connection = new SqliteConnection(connectionString);
            await connection.OpenAsync();
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = """
                INSERT INTO AspNetUsers (
                    Id, CreatedAtUtc, UserName, NormalizedUserName, Email, NormalizedEmail,
                    EmailConfirmed, PasswordHash, SecurityStamp, ConcurrencyStamp,
                    PhoneNumberConfirmed, TwoFactorEnabled, LockoutEnabled, AccessFailedCount
                )
                VALUES (
                    'legacy-user-1', '2026-12-15 10:00:00', 'legacy@example.com', 'LEGACY@EXAMPLE.COM',
                    'legacy@example.com', 'LEGACY@EXAMPLE.COM', 0, 'hash', 'stamp', 'conc',
                    0, 0, 1, 0
                );
                """;
            await cmd.ExecuteNonQueryAsync();
        }

        await using var migratedContext = CreateDbContext(connectionString);
        await migratedContext.Database.MigrateAsync();

        var migratedUser = await migratedContext.Users
            .AsNoTracking()
            .SingleAsync(u => u.Id == "legacy-user-1");

        Assert.Equal("legacy@example.com", migratedUser.Email);
        Assert.Equal(string.Empty, migratedUser.DisplayName);
    }

    [Fact]
    public void ModelSnapshot_MatchesCurrentDbContextModel()
    {
        var dbPath = Path.Combine(_tempDirectory, "snapshot-check.db");
        using var dbContext = CreateDbContext($"Data Source={dbPath}");

        var migrationsAssembly = dbContext.GetService<IMigrationsAssembly>();
        var modelDiffer = dbContext.GetService<IMigrationsModelDiffer>();
        var runtimeInitializer = dbContext.GetService<IModelRuntimeInitializer>();
        var designTimeModel = dbContext.GetService<IDesignTimeModel>().Model;

        Assert.NotNull(migrationsAssembly.ModelSnapshot);

        var snapshotModel = migrationsAssembly.ModelSnapshot.Model;
        if (snapshotModel is IMutableModel mutableModel)
        {
            snapshotModel = mutableModel.FinalizeModel();
        }

        snapshotModel = runtimeInitializer.Initialize(snapshotModel);

        var hasDifferences = modelDiffer.HasDifferences(
            snapshotModel.GetRelationalModel(),
            designTimeModel.GetRelationalModel());

        Assert.False(hasDifferences);
    }

    [Fact]
    public void LatestMigrationTargetModel_MatchesModelSnapshot()
    {
        var dbPath = Path.Combine(_tempDirectory, "latest-migration-target-check.db");
        using var dbContext = CreateDbContext($"Data Source={dbPath}");

        var migrationsAssembly = dbContext.GetService<IMigrationsAssembly>();
        var modelDiffer = dbContext.GetService<IMigrationsModelDiffer>();
        var runtimeInitializer = dbContext.GetService<IModelRuntimeInitializer>();

        Assert.NotNull(migrationsAssembly.ModelSnapshot);
        Assert.NotEmpty(migrationsAssembly.Migrations);

        var snapshotModel = migrationsAssembly.ModelSnapshot.Model;
        if (snapshotModel is IMutableModel mutableSnapshotModel)
        {
            snapshotModel = mutableSnapshotModel.FinalizeModel();
        }

        snapshotModel = runtimeInitializer.Initialize(snapshotModel);

        var latestMigrationEntry = migrationsAssembly.Migrations
            .OrderBy(entry => entry.Key, StringComparer.Ordinal)
            .Last();
        var latestMigration = migrationsAssembly.CreateMigration(
            latestMigrationEntry.Value,
            dbContext.Database.ProviderName!);

        var targetModel = latestMigration.TargetModel;
        if (targetModel is IMutableModel mutableTargetModel)
        {
            targetModel = mutableTargetModel.FinalizeModel();
        }

        targetModel = runtimeInitializer.Initialize(targetModel);

        var hasDifferences = modelDiffer.HasDifferences(
            targetModel.GetRelationalModel(),
            snapshotModel.GetRelationalModel());

        Assert.False(hasDifferences);
    }

    [Fact]
    public async Task Todos_PersistAndRetainAllFieldsAcrossDbContextInstances()
    {
        var dbPath = Path.Combine(_tempDirectory, "persist-records.db");
        var connectionString = $"Data Source={dbPath}";
        var createdAt = new DateTime(2026, 12, 13, 8, 30, 0, DateTimeKind.Utc);
        var deadline = new DateTime(2026, 12, 20, 17, 0, 0, DateTimeKind.Utc);

        int firstId;
        int secondId;

        await using (var writerContext = CreateDbContext(connectionString))
        {
            await writerContext.Database.MigrateAsync();
            var owner = await TestAuthHelper.SeedUserAsync(writerContext);

            var withDeadline = new Todo
            {
                Title = "Prepare quarterly release",
                Description = "Verify migrations and persistence layer.",
                IsCompleted = false,
                CreatedAt = createdAt,
                Deadline = deadline,
                UserId = owner.Id
            };

            var withoutDeadline = new Todo
            {
                Title = "Archive old notes",
                Description = string.Empty,
                IsCompleted = true,
                CreatedAt = createdAt.AddMinutes(5),
                Deadline = null,
                UserId = owner.Id
            };

            writerContext.Todos.AddRange(withDeadline, withoutDeadline);
            await writerContext.SaveChangesAsync();

            firstId = withDeadline.Id;
            secondId = withoutDeadline.Id;
        }

        Assert.True(firstId > 0);
        Assert.True(secondId > firstId);

        await using var readerContext = CreateDbContext(connectionString);
        var persistedTodos = await readerContext.Todos
            .AsNoTracking()
            .OrderBy(todo => todo.Id)
            .ToListAsync();

        Assert.Equal(2, persistedTodos.Count);

        Assert.Equal(firstId, persistedTodos[0].Id);
        Assert.Equal("Prepare quarterly release", persistedTodos[0].Title);
        Assert.Equal("Verify migrations and persistence layer.", persistedTodos[0].Description);
        Assert.False(persistedTodos[0].IsCompleted);
        Assert.Equal(createdAt, persistedTodos[0].CreatedAt);
        Assert.Equal(deadline, persistedTodos[0].Deadline);

        Assert.Equal(secondId, persistedTodos[1].Id);
        Assert.Equal("Archive old notes", persistedTodos[1].Title);
        Assert.Equal(string.Empty, persistedTodos[1].Description);
        Assert.True(persistedTodos[1].IsCompleted);
        Assert.Equal(createdAt.AddMinutes(5), persistedTodos[1].CreatedAt);
        Assert.Null(persistedTodos[1].Deadline);
    }

    [Fact]
    public async Task Todos_SupportUpdateAndDeletePersistence()
    {
        var dbPath = Path.Combine(_tempDirectory, "update-delete.db");
        var connectionString = $"Data Source={dbPath}";
        var createdAt = new DateTime(2026, 12, 13, 9, 0, 0, DateTimeKind.Utc);
        var updatedDeadline = new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);

        int todoId;
        await using (var createContext = CreateDbContext(connectionString))
        {
            await createContext.Database.MigrateAsync();
            var owner = await TestAuthHelper.SeedUserAsync(createContext);

            var todo = new Todo
            {
                Title = "Initial title",
                Description = "Initial description",
                IsCompleted = false,
                CreatedAt = createdAt,
                Deadline = null,
                UserId = owner.Id
            };

            createContext.Todos.Add(todo);
            await createContext.SaveChangesAsync();
            todoId = todo.Id;
        }

        await using (var updateContext = CreateDbContext(connectionString))
        {
            var todo = await updateContext.Todos.SingleAsync(item => item.Id == todoId);
            todo.Title = "Updated title";
            todo.Description = "Updated description";
            todo.IsCompleted = true;
            todo.Deadline = updatedDeadline;
            await updateContext.SaveChangesAsync();
        }

        await using (var verifyUpdateContext = CreateDbContext(connectionString))
        {
            var todo = await verifyUpdateContext.Todos.SingleAsync(item => item.Id == todoId);
            Assert.Equal("Updated title", todo.Title);
            Assert.Equal("Updated description", todo.Description);
            Assert.True(todo.IsCompleted);
            Assert.Equal(updatedDeadline, todo.Deadline);

            verifyUpdateContext.Todos.Remove(todo);
            await verifyUpdateContext.SaveChangesAsync();
        }

        await using var verifyDeleteContext = CreateDbContext(connectionString);
        var remainingCount = await verifyDeleteContext.Todos.CountAsync();
        Assert.Equal(0, remainingCount);
    }

    [Fact]
    public async Task Database_EnforcesRequiredTitleConstraint()
    {
        var dbPath = Path.Combine(_tempDirectory, "constraints-check.db");
        var connectionString = $"Data Source={dbPath}";

        await using var dbContext = CreateDbContext(connectionString);
        await dbContext.Database.MigrateAsync();
        var owner = await TestAuthHelper.SeedUserAsync(dbContext);

        dbContext.Todos.Add(new Todo
        {
            Title = null!,
            Description = "Missing title",
            IsCompleted = false,
            CreatedAt = DateTime.UtcNow,
            Deadline = null,
            UserId = owner.Id
        });

        await Assert.ThrowsAsync<DbUpdateException>(() => dbContext.SaveChangesAsync());
    }

    [Fact]
    public async Task Database_EnforcesRequiredUserIdForeignKeyConstraint()
    {
        var dbPath = Path.Combine(_tempDirectory, "userid-fk-check.db");
        var connectionString = $"Data Source={dbPath}";

        await using var dbContext = CreateDbContext(connectionString);
        await dbContext.Database.MigrateAsync();

        dbContext.Todos.Add(new Todo
        {
            Title = "Orphan todo",
            Description = "Missing owner",
            IsCompleted = false,
            CreatedAt = DateTime.UtcNow,
            UserId = "non-existent-user"
        });

        await Assert.ThrowsAsync<DbUpdateException>(() => dbContext.SaveChangesAsync());
    }

    [Fact]
    public async Task CategoriesAndTags_EnforcePerOwnerUniqueness_AllowingSameNamesForDifferentOwners()
    {
        var dbPath = Path.Combine(_tempDirectory, "per-owner-uniqueness.db");
        var connectionString = $"Data Source={dbPath}";

        await using var dbContext = CreateDbContext(connectionString);
        await dbContext.Database.MigrateAsync();

        var userA = await TestAuthHelper.SeedUserAsync(dbContext, "user-a@example.com");
        var userB = await TestAuthHelper.SeedUserAsync(dbContext, "user-b@example.com");

        dbContext.Categories.AddRange(
            new Category { Name = "Work", Color = "#3b82f6", UserId = userA.Id },
            new Category { Name = "Work", Color = "#ef4444", UserId = userB.Id });
        dbContext.Tags.AddRange(
            new Tag { Name = "Urgent", Color = "#f59e0b", UserId = userA.Id },
            new Tag { Name = "Urgent", Color = "#10b981", UserId = userB.Id });
        await dbContext.SaveChangesAsync();

        dbContext.Categories.Add(new Category { Name = "Work", Color = "#000000", UserId = userA.Id });
        await Assert.ThrowsAsync<DbUpdateException>(() => dbContext.SaveChangesAsync());
    }

    [Fact]
    public async Task HostStartup_InitializesDatabaseAndRetainsTodosAcrossRestart()
    {
        var dbPath = Path.Combine(_tempDirectory, "host-restart", "todoapp.db");
        var connectionString = $"Data Source={dbPath}";
        var createdAt = new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);
        var deadline = new DateTime(2026, 12, 15, 18, 0, 0, DateTimeKind.Utc);

        int persistedId;

        using (var firstHost = new SqliteWebApplicationFactory(connectionString))
        {
            using var client = firstHost.CreateClient();
            using var healthResponse = await client.GetAsync("/health");
            Assert.Equal(HttpStatusCode.OK, healthResponse.StatusCode);

            using var scope = firstHost.Services.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<TodoDbContext>();
            var owner = await TestAuthHelper.SeedUserAsync(dbContext, "restart-host@example.com");

            var todo = new Todo
            {
                Title = "Survive application restart",
                Description = "Stored in file-backed SQLite database.",
                IsCompleted = false,
                CreatedAt = createdAt,
                Deadline = deadline,
                UserId = owner.Id
            };

            dbContext.Todos.Add(todo);
            await dbContext.SaveChangesAsync();
            persistedId = todo.Id;
        }

        SqliteConnection.ClearAllPools();

        using (var restartedHost = new SqliteWebApplicationFactory(connectionString))
        {
            using var client = restartedHost.CreateClient();
            using var healthResponse = await client.GetAsync("/health");
            Assert.Equal(HttpStatusCode.OK, healthResponse.StatusCode);

            using var scope = restartedHost.Services.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<TodoDbContext>();

            var retained = await dbContext.Todos
                .AsNoTracking()
                .SingleOrDefaultAsync(item => item.Id == persistedId);

            Assert.NotNull(retained);
            Assert.Equal("Survive application restart", retained.Title);
            Assert.Equal("Stored in file-backed SQLite database.", retained.Description);
            Assert.False(retained.IsCompleted);
            Assert.Equal(createdAt, retained.CreatedAt);
            Assert.Equal(deadline, retained.Deadline);
        }
    }

    [Fact]
    public void DesignTimeFactory_CreatesSqliteConfiguredDbContext()
    {
        var factory = new TodoDbContextFactory();
        using var dbContext = factory.CreateDbContext(Array.Empty<string>());

        Assert.NotNull(dbContext);
        Assert.True(dbContext.Database.IsSqlite());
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

    private static async Task<bool> TableExistsAsync(string connectionString, string tableName)
    {
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $name;";
        command.Parameters.AddWithValue("$name", tableName);

        var count = Convert.ToInt32(await command.ExecuteScalarAsync());
        return count == 1;
    }

    private static async Task<Dictionary<string, ColumnInfo>> GetTableColumnsAsync(
        string connectionString,
        string tableName)
    {
        var columns = new Dictionary<string, ColumnInfo>(StringComparer.Ordinal);

        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA table_info('{tableName}');";

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var name = reader.GetString(1);
            var type = reader.GetString(2);
            var notNull = reader.GetInt32(3) == 1;
            var isPrimaryKey = reader.GetInt32(5) == 1;
            columns[name] = new ColumnInfo(name, type, notNull, isPrimaryKey);
        }

        return columns;
    }

    private static async Task<HashSet<string>> GetTableIndexesAsync(
        string connectionString,
        string tableName)
    {
        var indexes = new HashSet<string>(StringComparer.Ordinal);

        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'index' AND tbl_name = $tableName;";
        command.Parameters.AddWithValue("$tableName", tableName);

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            indexes.Add(reader.GetString(0));
        }

        return indexes;
    }

    private static void AssertColumn(
        IReadOnlyDictionary<string, ColumnInfo> columns,
        string name,
        string expectedType,
        bool notNull,
        bool isPrimaryKey)
    {
        Assert.True(columns.TryGetValue(name, out var column), $"Expected column '{name}' to exist.");
        Assert.Equal(expectedType, column.Type);
        Assert.Equal(notNull, column.NotNull);
        Assert.Equal(isPrimaryKey, column.IsPrimaryKey);
    }

    private sealed record ColumnInfo(string Name, string Type, bool NotNull, bool IsPrimaryKey);

    private sealed class SqliteWebApplicationFactory : WebApplicationFactory<Program>
    {
        private readonly string _connectionString;

        public SqliteWebApplicationFactory(string connectionString)
        {
            _connectionString = connectionString;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = _connectionString,
                    ["Persistence:AutoMigrate"] = "true"
                });
            });
        }
    }
}
