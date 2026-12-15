using System.Net;
using System.Net.Http.Json;
using System.Text;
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
using TodoApp.Api.Services;
using Xunit;

namespace TodoApp.Api.Tests;

/// <summary>
/// Integration and persistence tests for <c>PATCH /api/todos/{id}/completion</c>.
/// </summary>
public sealed class TodoCompletionEndpointsTests
{
    private static readonly JsonSerializerOptions JsonOptions = TodoJsonOptions.CreateDefault();

    [Fact]
    public void Services_ResolveTodoCompletionService()
    {
        using var factory = new TodoCompletionApiFactory();
        using var scope = factory.Services.CreateScope();

        var service = scope.ServiceProvider.GetService<ITodoCompletionService>();

        Assert.NotNull(service);
        Assert.IsType<TodoCompletionService>(service);
    }

    [Fact]
    public async Task PatchCompletion_WhenCompletingActiveTodo_ReturnsUpdatedDtoAndPersists()
    {
        using var factory = new TodoCompletionApiFactory();
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(factory);
        var createdAt = new DateTime(2026, 12, 13, 8, 30, 0, DateTimeKind.Utc);
        var deadline = new DateTime(2026, 12, 20, 18, 0, 0, DateTimeKind.Utc);

        var seeded = await SeedTodoAsync(factory, session.UserId, new Todo
        {
            Title = "Finish completion API",
            Description = "Implement PATCH completion endpoint and tests.",
            IsCompleted = false,
            CreatedAt = createdAt,
            Deadline = deadline,
            Priority = TodoPriority.High
        });

        var client = session.Client;
        using var response = await SendPatchJsonAsync(
            client,
            TodoApiRoutes.TodoCompletion(seeded.Id),
            """{"isCompleted":true}""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        var rawJson = await response.Content.ReadAsStringAsync();
        using (var document = JsonDocument.Parse(rawJson))
        {
            Assert.True(document.RootElement.TryGetProperty("id", out _));
            Assert.True(document.RootElement.TryGetProperty("title", out _));
            Assert.True(document.RootElement.TryGetProperty("description", out _));
            Assert.True(document.RootElement.TryGetProperty("isCompleted", out var completedElement));
            Assert.True(completedElement.GetBoolean());
            Assert.Equal("high", document.RootElement.GetProperty("priority").GetString());
            Assert.EndsWith("Z", document.RootElement.GetProperty("createdAt").GetString());
            Assert.EndsWith("Z", document.RootElement.GetProperty("deadline").GetString());
        }

        var updated = JsonSerializer.Deserialize<TodoItemDto>(rawJson, JsonOptions);
        Assert.NotNull(updated);
        Assert.Equal(seeded.Id, updated.Id);
        Assert.Equal("Finish completion API", updated.Title);
        Assert.Equal("Implement PATCH completion endpoint and tests.", updated.Description);
        Assert.True(updated.IsCompleted);
        Assert.Equal(TodoPriority.High, updated.Priority);
        Assert.Equal(createdAt, updated.CreatedAt);
        Assert.Equal(DateTimeKind.Utc, updated.CreatedAt.Kind);
        Assert.True(updated.Deadline.HasValue);
        Assert.Equal(deadline, updated.Deadline.Value);
        Assert.Equal(DateTimeKind.Utc, updated.Deadline.Value.Kind);

        var persisted = await FindTodoFromDatabaseAsync(factory, seeded.Id);
        Assert.NotNull(persisted);
        Assert.True(persisted.IsCompleted);
        Assert.Equal("Finish completion API", persisted.Title);
        Assert.Equal("Implement PATCH completion endpoint and tests.", persisted.Description);
        Assert.Equal(createdAt, TodoDeadlineConventions.NormalizeToUtc(persisted.CreatedAt));
        Assert.Equal(deadline, TodoDeadlineConventions.NormalizeToUtc(persisted.Deadline));

        using var getResponse = await client.GetAsync(TodoApiRoutes.TodoById(seeded.Id));
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
        var fetched = await getResponse.Content.ReadFromJsonAsync<TodoItemDto>(JsonOptions);
        Assert.NotNull(fetched);
        Assert.True(fetched.IsCompleted);
    }

    [Fact]
    public async Task PatchCompletion_WhenReopeningCompletedTodo_ReturnsUpdatedDtoAndPersists()
    {
        using var factory = new TodoCompletionApiFactory();
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(factory);
        var createdAt = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);

        var seeded = await SeedTodoAsync(factory, session.UserId, new Todo
        {
            Title = "Reopenable task",
            Description = string.Empty,
            IsCompleted = true,
            CreatedAt = createdAt,
            Deadline = null
        });

        var client = session.Client;
        using var response = await SendPatchJsonAsync(
            client,
            TodoApiRoutes.TodoCompletion(seeded.Id),
            """{"isCompleted":false}""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        var updated = await response.Content.ReadFromJsonAsync<TodoItemDto>(JsonOptions);
        Assert.NotNull(updated);
        Assert.Equal(seeded.Id, updated.Id);
        Assert.Equal("Reopenable task", updated.Title);
        Assert.Equal(string.Empty, updated.Description);
        Assert.False(updated.IsCompleted);
        Assert.Equal(createdAt, updated.CreatedAt);
        Assert.Null(updated.Deadline);

        var persisted = await FindTodoFromDatabaseAsync(factory, seeded.Id);
        Assert.NotNull(persisted);
        Assert.False(persisted.IsCompleted);
        Assert.Null(persisted.Deadline);

        using var getResponse = await client.GetAsync(TodoApiRoutes.TodoById(seeded.Id));
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
        var fetched = await getResponse.Content.ReadFromJsonAsync<TodoItemDto>(JsonOptions);
        Assert.NotNull(fetched);
        Assert.False(fetched.IsCompleted);
    }

    [Fact]
    public async Task PatchCompletion_CompleteAndReopenPersistAcrossHostRestarts()
    {
        var databasePath = Path.Combine(
            Path.GetTempPath(),
            $"todoapp-completion-restart-{Guid.NewGuid():N}.db");

        try
        {
            var ownerEmail = $"completion-restart-{Guid.NewGuid():N}@example.com";
            var createdAt = new DateTime(2026, 12, 13, 9, 0, 0, DateTimeKind.Utc);
            int todoId;

            using (var firstHost = new TodoCompletionApiFactory(databasePath, deleteOnDispose: false))
            {
                using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(firstHost, ownerEmail);
                var seeded = await SeedTodoAsync(firstHost, session.UserId, new Todo
                {
                    Title = "Restart persistence verification",
                    Description = "Verify completion state survives restarts.",
                    IsCompleted = false,
                    CreatedAt = createdAt,
                    Deadline = null
                });
                todoId = seeded.Id;

                using var completeResponse = await SendPatchJsonAsync(
                    session.Client,
                    TodoApiRoutes.TodoCompletion(todoId),
                    """{"isCompleted":true}""");
                Assert.Equal(HttpStatusCode.OK, completeResponse.StatusCode);
            }

            SqliteConnection.ClearAllPools();

            using (var secondHost = new TodoCompletionApiFactory(databasePath, deleteOnDispose: false))
            {
                using var session = await TestAuthHelper.LoginAuthenticatedSessionAsync(secondHost, ownerEmail);
                var client = session.Client;
                using var getCompleted = await client.GetAsync(TodoApiRoutes.TodoById(todoId));
                Assert.Equal(HttpStatusCode.OK, getCompleted.StatusCode);
                var completedDto = await getCompleted.Content.ReadFromJsonAsync<TodoItemDto>(JsonOptions);
                Assert.NotNull(completedDto);
                Assert.True(completedDto.IsCompleted);

                using var reopenResponse = await SendPatchJsonAsync(
                    client,
                    TodoApiRoutes.TodoCompletion(todoId),
                    """{"isCompleted":false}""");
                Assert.Equal(HttpStatusCode.OK, reopenResponse.StatusCode);
            }

            SqliteConnection.ClearAllPools();

            using (var thirdHost = new TodoCompletionApiFactory(databasePath, deleteOnDispose: false))
            {
                using var session = await TestAuthHelper.LoginAuthenticatedSessionAsync(thirdHost, ownerEmail);
                using var getReopened = await session.Client.GetAsync(TodoApiRoutes.TodoById(todoId));
                Assert.Equal(HttpStatusCode.OK, getReopened.StatusCode);
                var reopenedDto = await getReopened.Content.ReadFromJsonAsync<TodoItemDto>(JsonOptions);
                Assert.NotNull(reopenedDto);
                Assert.False(reopenedDto.IsCompleted);
                Assert.Equal("Restart persistence verification", reopenedDto.Title);
                Assert.Equal(createdAt, reopenedDto.CreatedAt);
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            TodoCompletionApiFactory.DeleteDatabaseFiles(databasePath);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PatchCompletion_WhenStateIsUnchanged_IsIdempotentAndPreservesFields(bool initialState)
    {
        using var factory = new TodoCompletionApiFactory();
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(factory);
        var createdAt = new DateTime(2026, 12, 11, 14, 15, 0, DateTimeKind.Utc);
        var deadline = new DateTime(2026, 12, 22, 16, 0, 0, DateTimeKind.Utc);

        var seeded = await SeedTodoAsync(factory, session.UserId, new Todo
        {
            Title = "Idempotent todo",
            Description = "Should remain unchanged when patched with same state.",
            IsCompleted = initialState,
            CreatedAt = createdAt,
            Deadline = deadline
        });

        var client = session.Client;
        var payloadJson = initialState ? """{"isCompleted":true}""" : """{"isCompleted":false}""";
        using var response = await SendPatchJsonAsync(
            client,
            TodoApiRoutes.TodoCompletion(seeded.Id),
            payloadJson);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var updated = await response.Content.ReadFromJsonAsync<TodoItemDto>(JsonOptions);
        Assert.NotNull(updated);
        Assert.Equal(initialState, updated.IsCompleted);
        Assert.Equal("Idempotent todo", updated.Title);
        Assert.Equal("Should remain unchanged when patched with same state.", updated.Description);
        Assert.Equal(createdAt, updated.CreatedAt);
        Assert.Equal(deadline, updated.Deadline);

        var persisted = await FindTodoFromDatabaseAsync(factory, seeded.Id);
        Assert.NotNull(persisted);
        Assert.Equal(initialState, persisted.IsCompleted);
    }

    [Fact]
    public async Task PatchCompletion_DoesNotAffectOtherTodos()
    {
        using var factory = new TodoCompletionApiFactory();
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(factory);
        var createdAt = new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);

        var targetTodo = await SeedTodoAsync(factory, session.UserId, new Todo
        {
            Title = "Target todo",
            Description = "Will be completed.",
            IsCompleted = false,
            CreatedAt = createdAt
        });

        var unaffectedTodo = await SeedTodoAsync(factory, session.UserId, new Todo
        {
            Title = "Unaffected todo",
            Description = "Must stay active.",
            IsCompleted = false,
            CreatedAt = createdAt.AddMinutes(1)
        });

        var client = session.Client;
        using var response = await SendPatchJsonAsync(
            client,
            TodoApiRoutes.TodoCompletion(targetTodo.Id),
            """{"isCompleted":true}""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var reloadedTarget = await FindTodoFromDatabaseAsync(factory, targetTodo.Id);
        var reloadedUnaffected = await FindTodoFromDatabaseAsync(factory, unaffectedTodo.Id);

        Assert.NotNull(reloadedTarget);
        Assert.True(reloadedTarget.IsCompleted);
        Assert.NotNull(reloadedUnaffected);
        Assert.False(reloadedUnaffected.IsCompleted);
    }

    [Fact]
    public async Task PatchCompletion_WhenTodoDoesNotExist_Returns404ProblemDetails()
    {
        using var factory = new TodoCompletionApiFactory();
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(factory);

        using var response = await SendPatchJsonAsync(
            client,
            TodoApiRoutes.TodoCompletion(99999),
            """{"isCompleted":true}""");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var error = await response.Content.ReadFromJsonAsync<ApiErrorResponse>(JsonOptions);
        Assert.NotNull(error);
        Assert.Equal(404, error.Status);
        Assert.Equal(ApiErrorTypes.NotFound, error.Type);
        Assert.Equal(ApiErrorCodes.TodoNotFound, error.ErrorCode);
        Assert.Equal(TodoApiRoutes.TodoCompletion(99999), error.Instance);
        Assert.NotNull(error.Detail);
        Assert.Contains("99999", error.Detail);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task PatchCompletion_WhenIdIsNonPositive_Returns400ValidationProblem(int invalidId)
    {
        using var factory = new TodoCompletionApiFactory();
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(factory);

        using var response = await SendPatchJsonAsync(
            client,
            TodoApiRoutes.TodoCompletion(invalidId),
            """{"isCompleted":true}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var error = await response.Content.ReadFromJsonAsync<ApiValidationErrorResponse>(JsonOptions);
        Assert.NotNull(error);
        Assert.Equal(400, error.Status);
        Assert.Equal(ApiErrorTypes.ValidationFailed, error.Type);
        Assert.Equal(ApiErrorCodes.ValidationError, error.ErrorCode);
        Assert.True(error.Errors.ContainsKey("id"));
    }

    [Fact]
    public async Task PatchCompletion_WhenIdIsNotAnInteger_Returns400ProblemDetails()
    {
        using var factory = new TodoCompletionApiFactory();
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(factory);

        using var response = await SendPatchJsonAsync(
            client,
            "/api/todos/not-an-int/completion",
            """{"isCompleted":true}""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"isCompleted":null}""")]
    public async Task PatchCompletion_WhenIsCompletedIsMissingOrNull_Returns400AndDoesNotMutateTodo(string payloadJson)
    {
        using var factory = new TodoCompletionApiFactory();
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(factory);
        var seeded = await SeedTodoAsync(factory, session.UserId, new Todo
        {
            Title = "Validation guard todo",
            Description = "Should remain active on invalid PATCH.",
            IsCompleted = false,
            CreatedAt = new DateTime(2026, 12, 13, 11, 0, 0, DateTimeKind.Utc)
        });

        var client = session.Client;
        using var response = await SendPatchJsonAsync(
            client,
            TodoApiRoutes.TodoCompletion(seeded.Id),
            payloadJson);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var persisted = await FindTodoFromDatabaseAsync(factory, seeded.Id);
        Assert.NotNull(persisted);
        Assert.False(persisted.IsCompleted);
    }

    [Fact]
    public async Task PatchCompletion_WhenContentTypeIsUnsupported_Returns415ProblemDetails()
    {
        using var factory = new TodoCompletionApiFactory();
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(factory);
        var seeded = await SeedTodoAsync(factory, session.UserId, new Todo
        {
            Title = "Media type check",
            Description = string.Empty,
            IsCompleted = false,
            CreatedAt = new DateTime(2026, 12, 13, 11, 30, 0, DateTimeKind.Utc)
        });

        var client = session.Client;
        using var request = new HttpRequestMessage(HttpMethod.Patch, TodoApiRoutes.TodoCompletion(seeded.Id))
        {
            Content = new StringContent("""{"isCompleted":true}""", Encoding.UTF8, "text/plain")
        };

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var persisted = await FindTodoFromDatabaseAsync(factory, seeded.Id);
        Assert.NotNull(persisted);
        Assert.False(persisted.IsCompleted);
    }

    private static async Task<Todo> SeedTodoAsync(WebApplicationFactory<Program> factory, string userId, Todo todo)
    {
        todo.UserId = userId;
        using var scope = factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<TodoDbContext>();
        dbContext.Todos.Add(todo);
        await dbContext.SaveChangesAsync();
        return todo;
    }

    private static async Task<Todo?> FindTodoFromDatabaseAsync(WebApplicationFactory<Program> factory, int id)
    {
        using var scope = factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<TodoDbContext>();
        return await dbContext.Todos
            .AsNoTracking()
            .SingleOrDefaultAsync(todo => todo.Id == id);
    }

    private static async Task<HttpResponseMessage> SendPatchJsonAsync(HttpClient client, string url, string rawJson)
    {
        using var request = new HttpRequestMessage(HttpMethod.Patch, url)
        {
            Content = new StringContent(rawJson, Encoding.UTF8, "application/json")
        };

        return await client.SendAsync(request);
    }

    private sealed class TodoCompletionApiFactory : WebApplicationFactory<Program>
    {
        private readonly string _databasePath;
        private readonly bool _deleteOnDispose;

        public TodoCompletionApiFactory(string? databasePath = null, bool deleteOnDispose = true)
        {
            _databasePath = databasePath ?? Path.Combine(
                Path.GetTempPath(),
                $"todoapp-completion-tests-{Guid.NewGuid():N}.db");
            _deleteOnDispose = deleteOnDispose;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = $"Data Source={_databasePath}",
                    ["Persistence:AutoMigrate"] = "true"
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
                // Ignore transient file locks during test cleanup.
            }
        }
    }
}
