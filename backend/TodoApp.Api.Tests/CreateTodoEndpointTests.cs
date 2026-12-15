using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TodoApp.Api.Contracts;
using TodoApp.Api.Persistence;
using Xunit;

namespace TodoApp.Api.Tests;

/// <summary>
/// Integration tests verifying <c>POST /api/todos</c> creation, persistence, and validation rules.
/// </summary>
public sealed class CreateTodoEndpointTests
{
    private static readonly JsonSerializerOptions JsonOptions = TodoJsonOptions.CreateDefault();
    private static readonly DateTimeOffset FixedNowUtc = new(2026, 12, 13, 10, 15, 30, TimeSpan.Zero);

    [Fact]
    public async Task PostTodo_WithValidTitleDescriptionAndDeadline_ReturnsCreatedAndPersists()
    {
        var timeProvider = new FixedTimeProvider(FixedNowUtc);
        using var factory = new CreateTodoApiFactory(timeProvider);
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(factory);

        var deadlineUtc = new DateTime(2026, 12, 20, 18, 30, 0, DateTimeKind.Utc);
        var request = new CreateTodoRequest
        {
            Title = "  Prepare release checklist  ",
            Description = "  Verify migrations and API contracts  ",
            Deadline = deadlineUtc,
            Priority = TodoPriority.High
        };

        using var response = await client.PostAsJsonAsync(TodoApiRoutes.Todos, request, JsonOptions);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var rawJson = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(rawJson);
        Assert.True(document.RootElement.TryGetProperty("id", out _));
        Assert.True(document.RootElement.TryGetProperty("title", out _));
        Assert.True(document.RootElement.TryGetProperty("description", out _));
        Assert.True(document.RootElement.TryGetProperty("isCompleted", out _));
        Assert.True(document.RootElement.TryGetProperty("createdAt", out var createdAtElement));
        Assert.True(document.RootElement.TryGetProperty("deadline", out var deadlineElement));
        Assert.Equal("high", document.RootElement.GetProperty("priority").GetString());
        Assert.EndsWith("Z", createdAtElement.GetString(), StringComparison.Ordinal);
        Assert.EndsWith("Z", deadlineElement.GetString(), StringComparison.Ordinal);

        var created = JsonSerializer.Deserialize<TodoItemDto>(rawJson, JsonOptions);
        Assert.NotNull(created);
        Assert.True(created.Id >= TodoContractConstants.MinId);
        Assert.Equal(TodoApiRoutes.TodoById(created.Id), response.Headers.Location?.OriginalString);
        Assert.Equal("Prepare release checklist", created.Title);
        Assert.Equal("Verify migrations and API contracts", created.Description);
        Assert.False(created.IsCompleted);
        Assert.Equal(TodoPriority.High, created.Priority);
        Assert.Equal(FixedNowUtc.UtcDateTime, created.CreatedAt);
        Assert.Equal(DateTimeKind.Utc, created.CreatedAt.Kind);
        Assert.Equal(deadlineUtc, created.Deadline);
        Assert.Equal(DateTimeKind.Utc, created.Deadline!.Value.Kind);

        using var scope = factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<TodoDbContext>();
        var persisted = await dbContext.Todos
            .AsNoTracking()
            .SingleOrDefaultAsync(todo => todo.Id == created.Id);

        Assert.NotNull(persisted);
        Assert.Equal("Prepare release checklist", persisted.Title);
        Assert.Equal("Verify migrations and API contracts", persisted.Description);
        Assert.False(persisted.IsCompleted);
        Assert.Equal(TodoPriority.High, persisted.Priority);
        Assert.Equal(FixedNowUtc.UtcDateTime, TodoDeadlineConventions.NormalizeToUtc(persisted.CreatedAt));
        Assert.Equal(deadlineUtc, TodoDeadlineConventions.NormalizeToUtc(persisted.Deadline));
    }

    [Fact]
    public async Task PostTodo_WithoutOptionalDescriptionAndDeadline_PersistsDefaults()
    {
        var timeProvider = new FixedTimeProvider(FixedNowUtc);
        using var factory = new CreateTodoApiFactory(timeProvider);
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(factory);

        using var content = new StringContent(
            """{"title":"Buy groceries"}""",
            Encoding.UTF8,
            "application/json");

        using var response = await client.PostAsync(TodoApiRoutes.Todos, content);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var created = await response.Content.ReadFromJsonAsync<TodoItemDto>(JsonOptions);
        Assert.NotNull(created);
        Assert.Equal("Buy groceries", created.Title);
        Assert.Equal(string.Empty, created.Description);
        Assert.False(created.IsCompleted);
        Assert.Equal(TodoPriority.Medium, created.Priority);
        Assert.Equal(FixedNowUtc.UtcDateTime, created.CreatedAt);
        Assert.Null(created.Deadline);
        Assert.Equal(TodoApiRoutes.TodoById(created.Id), response.Headers.Location?.OriginalString);

        using var scope = factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<TodoDbContext>();
        var persisted = await dbContext.Todos
            .AsNoTracking()
            .SingleOrDefaultAsync(todo => todo.Id == created.Id);

        Assert.NotNull(persisted);
        Assert.Equal("Buy groceries", persisted.Title);
        Assert.Equal(string.Empty, persisted.Description);
        Assert.False(persisted.IsCompleted);
        Assert.Equal(TodoPriority.Medium, persisted.Priority);
        Assert.Null(persisted.Deadline);
    }

    [Theory]
    [InlineData("""{"title":"Low task","priority":"low"}""", TodoPriority.Low)]
    [InlineData("""{"title":"Medium task","priority":"medium"}""", TodoPriority.Medium)]
    [InlineData("""{"title":"High task","priority":"high"}""", TodoPriority.High)]
    [InlineData("""{"title":"Null priority task","priority":null}""", TodoPriority.Medium)]
    public async Task PostTodo_WithExplicitOrNullPriority_PersistsExpectedPriority(
        string payload,
        TodoPriority expectedPriority)
    {
        var timeProvider = new FixedTimeProvider(FixedNowUtc);
        using var factory = new CreateTodoApiFactory(timeProvider);
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(factory);

        using var content = new StringContent(payload, Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(TodoApiRoutes.Todos, content);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var created = await response.Content.ReadFromJsonAsync<TodoItemDto>(JsonOptions);
        Assert.NotNull(created);
        Assert.Equal(expectedPriority, created.Priority);

        using var scope = factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<TodoDbContext>();
        var persisted = await dbContext.Todos.AsNoTracking().SingleAsync(todo => todo.Id == created.Id);
        Assert.Equal(expectedPriority, persisted.Priority);
    }

    [Theory]
    [InlineData("""{"title":"Invalid priority","priority":"urgent"}""")]
    [InlineData("""{"title":"Numeric priority","priority":2}""")]
    public async Task PostTodo_WithInvalidPriority_ReturnsBadRequestAndDoesNotPersist(string payload)
    {
        var timeProvider = new FixedTimeProvider(FixedNowUtc);
        using var factory = new CreateTodoApiFactory(timeProvider);
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(factory);

        using var content = new StringContent(payload, Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(TodoApiRoutes.Todos, content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var scope = factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<TodoDbContext>();
        Assert.Equal(0, await dbContext.Todos.CountAsync());
    }

    [Fact]
    public async Task PostTodo_WithTimezoneOffsetDeadline_NormalizesToUtc()
    {
        var timeProvider = new FixedTimeProvider(FixedNowUtc);
        using var factory = new CreateTodoApiFactory(timeProvider);
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(factory);

        using var content = new StringContent(
            """{"title":"Submit report","deadline":"2026-12-20T20:30:00+02:00"}""",
            Encoding.UTF8,
            "application/json");

        using var response = await client.PostAsync(TodoApiRoutes.Todos, content);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var created = await response.Content.ReadFromJsonAsync<TodoItemDto>(JsonOptions);
        Assert.NotNull(created);
        var expectedUtc = new DateTime(2026, 12, 20, 18, 30, 0, DateTimeKind.Utc);
        Assert.Equal(expectedUtc, created.Deadline);
        Assert.Equal(DateTimeKind.Utc, created.Deadline!.Value.Kind);

        using var scope = factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<TodoDbContext>();
        var persisted = await dbContext.Todos
            .AsNoTracking()
            .SingleOrDefaultAsync(todo => todo.Id == created.Id);

        Assert.NotNull(persisted);
        Assert.Equal(expectedUtc, TodoDeadlineConventions.NormalizeToUtc(persisted.Deadline));
    }

    [Fact]
    public async Task PostTodo_WithPastDeadline_AllowsCreationAndPersists()
    {
        var timeProvider = new FixedTimeProvider(FixedNowUtc);
        using var factory = new CreateTodoApiFactory(timeProvider);
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(factory);

        var pastDeadline = new DateTime(2026, 12, 10, 9, 0, 0, DateTimeKind.Utc);
        var request = new CreateTodoRequest
        {
            Title = "Follow up on overdue invoice",
            Deadline = pastDeadline
        };

        using var response = await client.PostAsJsonAsync(TodoApiRoutes.Todos, request, JsonOptions);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var created = await response.Content.ReadFromJsonAsync<TodoItemDto>(JsonOptions);
        Assert.NotNull(created);
        Assert.Equal(pastDeadline, created.Deadline);
    }

    [Fact]
    public async Task PostTodo_AtMaxAllowedFieldLengths_ReturnsCreated()
    {
        var timeProvider = new FixedTimeProvider(FixedNowUtc);
        using var factory = new CreateTodoApiFactory(timeProvider);
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(factory);

        var maxTitle = new string('T', TodoContractConstants.TitleMaxLength);
        var maxDescription = new string('D', TodoContractConstants.DescriptionMaxLength);
        var request = new CreateTodoRequest
        {
            Title = maxTitle,
            Description = maxDescription
        };

        using var response = await client.PostAsJsonAsync(TodoApiRoutes.Todos, request, JsonOptions);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var created = await response.Content.ReadFromJsonAsync<TodoItemDto>(JsonOptions);
        Assert.NotNull(created);
        Assert.Equal(maxTitle, created.Title);
        Assert.Equal(maxDescription, created.Description);
    }

    [Fact]
    public async Task PostTodo_MultipleItems_AssignsDistinctIdsAndPersistsAll()
    {
        var timeProvider = new FixedTimeProvider(FixedNowUtc);
        using var factory = new CreateTodoApiFactory(timeProvider);
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(factory);

        using var firstResponse = await client.PostAsJsonAsync(
            TodoApiRoutes.Todos,
            new CreateTodoRequest { Title = "First task" },
            JsonOptions);
        using var secondResponse = await client.PostAsJsonAsync(
            TodoApiRoutes.Todos,
            new CreateTodoRequest { Title = "Second task" },
            JsonOptions);

        Assert.Equal(HttpStatusCode.Created, firstResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Created, secondResponse.StatusCode);

        var first = await firstResponse.Content.ReadFromJsonAsync<TodoItemDto>(JsonOptions);
        var second = await secondResponse.Content.ReadFromJsonAsync<TodoItemDto>(JsonOptions);

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.NotEqual(first.Id, second.Id);
        Assert.True(second.Id > first.Id);

        using var scope = factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<TodoDbContext>();
        var count = await dbContext.Todos.CountAsync();
        Assert.Equal(2, count);
    }

    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{"title":null}""")]
    [InlineData("""{"title":""}""")]
    [InlineData("""{"title":"   "}""")]
    [InlineData("""{"title":"\t\r\n"}""")]
    public async Task PostTodo_WithMissingOrEmptyTitle_ReturnsBadRequestAndDoesNotPersist(string payload)
    {
        var timeProvider = new FixedTimeProvider(FixedNowUtc);
        using var factory = new CreateTodoApiFactory(timeProvider);
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(factory);

        using var content = new StringContent(payload, Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(TodoApiRoutes.Todos, content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(JsonOptions);
        Assert.NotNull(problem);
        Assert.Contains(
            problem.Errors.Keys,
            key => key.Contains("title", StringComparison.OrdinalIgnoreCase));

        using var scope = factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<TodoDbContext>();
        Assert.Equal(0, await dbContext.Todos.CountAsync());
    }

    [Fact]
    public async Task PostTodo_WithTitleExceedingMaxLength_ReturnsBadRequestAndDoesNotPersist()
    {
        var timeProvider = new FixedTimeProvider(FixedNowUtc);
        using var factory = new CreateTodoApiFactory(timeProvider);
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(factory);

        var request = new CreateTodoRequest
        {
            Title = new string('A', TodoContractConstants.TitleMaxLength + 1)
        };

        using var response = await client.PostAsJsonAsync(TodoApiRoutes.Todos, request, JsonOptions);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(JsonOptions);
        Assert.NotNull(problem);
        Assert.Contains(
            problem.Errors.Keys,
            key => key.Contains("title", StringComparison.OrdinalIgnoreCase));

        using var scope = factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<TodoDbContext>();
        Assert.Equal(0, await dbContext.Todos.CountAsync());
    }

    [Fact]
    public async Task PostTodo_WithDescriptionExceedingMaxLength_ReturnsBadRequestAndDoesNotPersist()
    {
        var timeProvider = new FixedTimeProvider(FixedNowUtc);
        using var factory = new CreateTodoApiFactory(timeProvider);
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(factory);

        var request = new CreateTodoRequest
        {
            Title = "Valid title",
            Description = new string('B', TodoContractConstants.DescriptionMaxLength + 1)
        };

        using var response = await client.PostAsJsonAsync(TodoApiRoutes.Todos, request, JsonOptions);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(JsonOptions);
        Assert.NotNull(problem);
        Assert.Contains(
            problem.Errors.Keys,
            key => key.Contains("description", StringComparison.OrdinalIgnoreCase));

        using var scope = factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<TodoDbContext>();
        Assert.Equal(0, await dbContext.Todos.CountAsync());
    }

    [Theory]
    [InlineData("""{"title":"Valid title","deadline":"2026-12-20T18:30:00"}""")]
    [InlineData("""{"title":"Valid title","deadline":"not-a-timestamp"}""")]
    [InlineData("""{"title":"Valid title","deadline":""}""")]
    public async Task PostTodo_WithInvalidDeadline_ReturnsBadRequestAndDoesNotPersist(string payload)
    {
        var timeProvider = new FixedTimeProvider(FixedNowUtc);
        using var factory = new CreateTodoApiFactory(timeProvider);
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(factory);

        using var content = new StringContent(payload, Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(TodoApiRoutes.Todos, content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var scope = factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<TodoDbContext>();
        Assert.Equal(0, await dbContext.Todos.CountAsync());
    }

    [Fact]
    public async Task PostTodo_WithEmptyBody_ReturnsBadRequestAndDoesNotPersist()
    {
        var timeProvider = new FixedTimeProvider(FixedNowUtc);
        using var factory = new CreateTodoApiFactory(timeProvider);
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(factory);

        using var content = new StringContent(string.Empty, Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(TodoApiRoutes.Todos, content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var scope = factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<TodoDbContext>();
        Assert.Equal(0, await dbContext.Todos.CountAsync());
    }

    private sealed class FixedTimeProvider : TimeProvider
    {
        private readonly DateTimeOffset _utcNow;

        public FixedTimeProvider(DateTimeOffset utcNow)
        {
            _utcNow = utcNow;
        }

        public override DateTimeOffset GetUtcNow() => _utcNow;
    }

    private sealed class CreateTodoApiFactory : WebApplicationFactory<Program>
    {
        private readonly string _databasePath;
        private readonly TimeProvider _timeProvider;

        public CreateTodoApiFactory(TimeProvider timeProvider)
        {
            _timeProvider = timeProvider;
            _databasePath = Path.Combine(
                Path.GetTempPath(),
                $"todoapp-create-api-tests-{Guid.NewGuid():N}.db");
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

            builder.ConfigureServices(services =>
            {
                var descriptorsToRemove = services
                    .Where(descriptor =>
                        descriptor.ServiceType == typeof(DbContextOptions<TodoDbContext>)
                        || descriptor.ServiceType == typeof(DbContextOptions)
                        || descriptor.ServiceType == typeof(TimeProvider))
                    .ToList();

                foreach (var descriptor in descriptorsToRemove)
                {
                    services.Remove(descriptor);
                }

                services.AddDbContext<TodoDbContext>(options =>
                    options.UseSqlite(
                        $"Data Source={_databasePath}",
                        sqliteOptions => sqliteOptions.MigrationsAssembly(typeof(TodoDbContext).Assembly.GetName().Name)));

                services.AddSingleton(_timeProvider);
            });
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);

            if (disposing)
            {
                SqliteConnection.ClearAllPools();
                TryDeleteFile(_databasePath);
                TryDeleteFile($"{_databasePath}-wal");
                TryDeleteFile($"{_databasePath}-shm");
            }
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (IOException)
            {
            }
        }
    }
}
