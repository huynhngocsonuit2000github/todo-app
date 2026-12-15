using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TodoApp.Api.Contracts;
using TodoApp.Api.Entities;
using TodoApp.Api.Persistence;
using Xunit;

namespace TodoApp.Api.Tests.Controllers;

/// <summary>
/// Integration tests verifying <c>DELETE /api/todos/{id}</c> deletion, persistence,
/// route ID validation, and 404 responses.
/// </summary>
public sealed class DeleteTodoControllerTests : IDisposable
{
    private readonly string _databasePath;
    private readonly DeleteTodoApiFactory _factory;
    private readonly JsonSerializerOptions _jsonOptions = TodoJsonOptions.CreateDefault();

    public DeleteTodoControllerTests()
    {
        _databasePath = Path.Combine(
            Path.GetTempPath(),
            $"todoapp-delete-tests-{Guid.NewGuid():N}.db");

        _factory = new DeleteTodoApiFactory(_databasePath);
    }

    [Fact]
    public async Task DeleteTodo_ExistingTodo_Returns204AndRemovesRecord()
    {
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(_factory);
        var seededId = await SeedTodoAsync(_factory, session.UserId, new Todo
        {
            Title = "Todo to delete",
            Description = "Should no longer exist after DELETE.",
            IsCompleted = false,
            CreatedAt = new DateTime(2026, 12, 13, 8, 0, 0, DateTimeKind.Utc),
            Deadline = new DateTime(2026, 12, 20, 18, 0, 0, DateTimeKind.Utc)
        });

        var client = session.Client;
        using var response = await client.DeleteAsync(TodoApiRoutes.TodoById(seededId));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(string.Empty, await response.Content.ReadAsStringAsync());

        var persisted = await GetTodoByIdAsync(_factory, seededId);
        Assert.Null(persisted);

        using var getByIdResponse = await client.GetAsync(TodoApiRoutes.TodoById(seededId));
        Assert.Equal(HttpStatusCode.NotFound, getByIdResponse.StatusCode);

        using var listResponse = await client.GetAsync(TodoApiRoutes.Todos);
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var list = await listResponse.Content.ReadFromJsonAsync<TodoListResponse>(_jsonOptions);
        Assert.NotNull(list);
        Assert.Equal(0, list.TotalCount);
        Assert.Empty(list.Items);
    }

    [Fact]
    public async Task DeleteTodo_CompletedTodo_Returns204AndRemovesRecord()
    {
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(_factory);
        var seededId = await SeedTodoAsync(_factory, session.UserId, new Todo
        {
            Title = "Completed todo to delete",
            Description = string.Empty,
            IsCompleted = true,
            CreatedAt = new DateTime(2026, 12, 12, 9, 0, 0, DateTimeKind.Utc),
            Deadline = null
        });

        var client = session.Client;
        using var response = await client.DeleteAsync(TodoApiRoutes.TodoById(seededId));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        var persisted = await GetTodoByIdAsync(_factory, seededId);
        Assert.Null(persisted);
    }

    [Fact]
    public async Task DeleteTodo_DoesNotAffectOtherTodos()
    {
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(_factory);
        var targetId = await SeedTodoAsync(_factory, session.UserId, new Todo
        {
            Title = "Delete target",
            Description = "First item",
            IsCompleted = false,
            CreatedAt = new DateTime(2026, 12, 13, 8, 0, 0, DateTimeKind.Utc)
        });

        var remainingCreatedAt = new DateTime(2026, 12, 13, 9, 0, 0, DateTimeKind.Utc);
        var remainingId = await SeedTodoAsync(_factory, session.UserId, new Todo
        {
            Title = "Remaining todo",
            Description = "Must stay persisted",
            IsCompleted = true,
            CreatedAt = remainingCreatedAt
        });

        var client = session.Client;
        using var response = await client.DeleteAsync(TodoApiRoutes.TodoById(targetId));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        Assert.Null(await GetTodoByIdAsync(_factory, targetId));

        var remaining = await GetTodoByIdAsync(_factory, remainingId);
        Assert.NotNull(remaining);
        Assert.Equal("Remaining todo", remaining.Title);
        Assert.Equal("Must stay persisted", remaining.Description);
        Assert.True(remaining.IsCompleted);
        Assert.Equal(remainingCreatedAt, TodoDeadlineConventions.NormalizeToUtc(remaining.CreatedAt));

        using var listResponse = await client.GetAsync(TodoApiRoutes.Todos);
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var list = await listResponse.Content.ReadFromJsonAsync<TodoListResponse>(_jsonOptions);
        Assert.NotNull(list);
        Assert.Equal(1, list.TotalCount);
        var item = Assert.Single(list.Items);
        Assert.Equal(remainingId, item.Id);
    }

    [Fact]
    public async Task DeleteTodo_SubsequentDeleteForSameId_Returns404ProblemDetails()
    {
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(_factory);
        var seededId = await SeedTodoAsync(_factory, session.UserId, new Todo
        {
            Title = "Delete twice",
            Description = string.Empty,
            IsCompleted = false,
            CreatedAt = new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc)
        });

        var client = session.Client;

        using var firstResponse = await client.DeleteAsync(TodoApiRoutes.TodoById(seededId));
        Assert.Equal(HttpStatusCode.NoContent, firstResponse.StatusCode);

        using var secondResponse = await client.DeleteAsync(TodoApiRoutes.TodoById(seededId));
        Assert.Equal(HttpStatusCode.NotFound, secondResponse.StatusCode);
        Assert.Equal("application/problem+json", secondResponse.Content.Headers.ContentType?.MediaType);

        var error = await secondResponse.Content.ReadFromJsonAsync<ApiErrorResponse>(_jsonOptions);
        Assert.NotNull(error);
        Assert.Equal(404, error.Status);
        Assert.Equal(ApiErrorCodes.TodoNotFound, error.ErrorCode);
        Assert.Equal(ApiErrorTypes.NotFound, error.Type);
        Assert.Equal(TodoApiRoutes.TodoById(seededId), error.Instance);
    }

    [Fact]
    public async Task DeleteTodo_NonExistentId_Returns404ProblemDetails()
    {
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(_factory);
        using var response = await client.DeleteAsync(TodoApiRoutes.TodoById(99999));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var error = await response.Content.ReadFromJsonAsync<ApiErrorResponse>(_jsonOptions);
        Assert.NotNull(error);
        Assert.Equal(404, error.Status);
        Assert.Equal(ApiErrorCodes.TodoNotFound, error.ErrorCode);
        Assert.Equal(ApiErrorTypes.NotFound, error.Type);
        Assert.Equal("/api/todos/99999", error.Instance);
        Assert.NotNull(error.Detail);
        Assert.Contains("99999", error.Detail);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("abc")]
    public async Task DeleteTodo_InvalidRouteId_Returns400ValidationError(string rawId)
    {
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(_factory);
        using var response = await client.DeleteAsync($"{TodoApiRoutes.Todos}/{rawId}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var error = await response.Content.ReadFromJsonAsync<ApiValidationErrorResponse>(_jsonOptions);
        Assert.NotNull(error);
        Assert.Equal(400, error.Status);
        Assert.Equal(ApiErrorCodes.ValidationError, error.ErrorCode);
        Assert.Equal(ApiErrorTypes.ValidationFailed, error.Type);
        Assert.True(error.Errors.ContainsKey("id"));
    }

    [Fact]
    public async Task DeleteTodo_DeletionPersistsAcrossHostRestarts()
    {
        var restartDbPath = Path.Combine(
            Path.GetTempPath(),
            $"todoapp-delete-restart-{Guid.NewGuid():N}.db");

        try
        {
            var ownerEmail = $"delete-restart-{Guid.NewGuid():N}@example.com";
            int deletedId;
            int keptId;

            using (var firstHost = new DeleteTodoApiFactory(restartDbPath, deleteOnDispose: false))
            {
                using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(firstHost, ownerEmail);
                deletedId = await SeedTodoAsync(firstHost, session.UserId, new Todo
                {
                    Title = "Deleted before restart",
                    Description = "Should remain deleted.",
                    IsCompleted = false,
                    CreatedAt = new DateTime(2026, 12, 13, 11, 0, 0, DateTimeKind.Utc)
                });

                keptId = await SeedTodoAsync(firstHost, session.UserId, new Todo
                {
                    Title = "Kept across restart",
                    Description = "Should still exist.",
                    IsCompleted = false,
                    CreatedAt = new DateTime(2026, 12, 13, 11, 5, 0, DateTimeKind.Utc)
                });

                using var deleteResponse = await session.Client.DeleteAsync(TodoApiRoutes.TodoById(deletedId));
                Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);
            }

            SqliteConnection.ClearAllPools();

            using (var secondHost = new DeleteTodoApiFactory(restartDbPath, deleteOnDispose: false))
            {
                using var session = await TestAuthHelper.LoginAuthenticatedSessionAsync(secondHost, ownerEmail);
                var client = session.Client;

                using var deletedGet = await client.GetAsync(TodoApiRoutes.TodoById(deletedId));
                Assert.Equal(HttpStatusCode.NotFound, deletedGet.StatusCode);

                using var listResponse = await client.GetAsync(TodoApiRoutes.Todos);
                Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
                var list = await listResponse.Content.ReadFromJsonAsync<TodoListResponse>(_jsonOptions);
                Assert.NotNull(list);
                Assert.Equal(1, list.TotalCount);
                var item = Assert.Single(list.Items);
                Assert.Equal(keptId, item.Id);
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            DeleteTodoApiFactory.DeleteDatabaseFiles(restartDbPath);
        }
    }

    private static async Task<int> SeedTodoAsync(WebApplicationFactory<Program> factory, string userId, Todo todo)
    {
        todo.UserId = userId;
        using var scope = factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<TodoDbContext>();
        dbContext.Todos.Add(todo);
        await dbContext.SaveChangesAsync();
        return todo.Id;
    }

    private static async Task<Todo?> GetTodoByIdAsync(WebApplicationFactory<Program> factory, int id)
    {
        using var scope = factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<TodoDbContext>();
        return await dbContext.Todos
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == id);
    }

    public void Dispose()
    {
        _factory.Dispose();
    }

    private sealed class DeleteTodoApiFactory : WebApplicationFactory<Program>
    {
        private readonly string _databasePath;
        private readonly bool _deleteOnDispose;

        public DeleteTodoApiFactory(string databasePath, bool deleteOnDispose = true)
        {
            _databasePath = databasePath;
            _deleteOnDispose = deleteOnDispose;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [$"ConnectionStrings:{PersistenceOptions.ConnectionStringName}"] = $"Data Source={_databasePath}",
                    [$"{PersistenceOptions.SectionName}:AutoMigrate"] = "true"
                });
            });
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);

            if (disposing && _deleteOnDispose)
            {
                SqliteConnection.ClearAllPools();
                DeleteDatabaseFiles(_databasePath);
            }
        }

        public static void DeleteDatabaseFiles(string databasePath)
        {
            TryDeleteFile(databasePath);
            TryDeleteFile($"{databasePath}-shm");
            TryDeleteFile($"{databasePath}-wal");
        }

        private static void TryDeleteFile(string path)
        {
            if (!File.Exists(path))
            {
                return;
            }

            try
            {
                File.Delete(path);
            }
            catch (IOException)
            {
            }
        }
    }
}
