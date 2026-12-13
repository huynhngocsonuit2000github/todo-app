using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TodoApp.Api.Contracts;
using TodoApp.Api.Entities;
using TodoApp.Api.Persistence;
using TodoApp.Api.Services;
using Xunit;

namespace TodoApp.Api.Tests.Controllers;

/// <summary>
/// Integration tests for the todo read endpoints (<c>GET /api/todos</c> and <c>GET /api/todos/{id}</c>).
/// </summary>
public sealed class TodosReadControllerTests : IDisposable
{
    private readonly string _tempDirectory;

    public TodosReadControllerTests()
    {
        _tempDirectory = Path.Combine(
            Path.GetTempPath(),
            $"todoapp-read-api-tests-{Guid.NewGuid():N}");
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
    public async Task GetAll_WhenDatabaseIsEmpty_ReturnsOkWithEmptyItemsAndZeroTotalCount()
    {
        using var factory = CreateFactory("empty-list.db");
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(TodoApiRoutes.Todos);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var rawJson = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(rawJson);
        Assert.Equal(JsonValueKind.Array, document.RootElement.GetProperty("items").ValueKind);
        Assert.Equal(0, document.RootElement.GetProperty("items").GetArrayLength());
        Assert.Equal(0, document.RootElement.GetProperty("totalCount").GetInt32());

        var payload = JsonSerializer.Deserialize<TodoListResponse>(rawJson, TodoJsonOptions.CreateDefault());
        Assert.NotNull(payload);
        Assert.Empty(payload.Items);
        Assert.Equal(0, payload.TotalCount);
    }

    [Fact]
    public async Task GetById_WhenDatabaseIsEmpty_ReturnsNotFound()
    {
        using var factory = CreateFactory("empty-detail.db");
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(TodoApiRoutes.TodoById(1));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.NotNull(problem);
        Assert.Equal(StatusCodes.Status404NotFound, problem.Status);
    }

    [Fact]
    public async Task GetAll_WhenTodosExist_ReturnsAllPersistedTodosOrderedByCreatedAtDescThenIdDesc()
    {
        using var factory = CreateFactory("list-persisted.db");
        var sharedCreatedAt = new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);
        var olderCreatedAt = new DateTime(2026, 12, 12, 9, 30, 0, DateTimeKind.Utc);
        var deadline = new DateTime(2026, 12, 20, 17, 0, 0, DateTimeKind.Utc);

        var seededIds = await SeedTodosAsync(
            factory,
            new Todo
            {
                Title = "Older todo",
                Description = "Created first.",
                IsCompleted = true,
                CreatedAt = olderCreatedAt,
                Deadline = null
            },
            new Todo
            {
                Title = "Same timestamp earlier ID",
                Description = string.Empty,
                IsCompleted = false,
                CreatedAt = sharedCreatedAt,
                Deadline = deadline
            },
            new Todo
            {
                Title = "Same timestamp later ID",
                Description = "Should appear first.",
                IsCompleted = false,
                CreatedAt = sharedCreatedAt,
                Deadline = null
            });

        using var client = factory.CreateClient();
        using var response = await client.GetAsync(TodoApiRoutes.Todos);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var rawJson = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(rawJson);
        var itemsJson = document.RootElement.GetProperty("items");
        Assert.Equal(3, itemsJson.GetArrayLength());
        Assert.Equal(3, document.RootElement.GetProperty("totalCount").GetInt32());

        var firstJson = itemsJson[0];
        Assert.True(firstJson.TryGetProperty("id", out _));
        Assert.True(firstJson.TryGetProperty("title", out _));
        Assert.True(firstJson.TryGetProperty("description", out _));
        Assert.True(firstJson.TryGetProperty("isCompleted", out _));
        Assert.Equal("medium", firstJson.GetProperty("priority").GetString());
        Assert.EndsWith("Z", firstJson.GetProperty("createdAt").GetString(), StringComparison.Ordinal);
        Assert.Equal(JsonValueKind.Null, firstJson.GetProperty("deadline").ValueKind);

        var payload = JsonSerializer.Deserialize<TodoListResponse>(rawJson, TodoJsonOptions.CreateDefault());
        Assert.NotNull(payload);
        Assert.Equal(3, payload.TotalCount);
        Assert.Equal(3, payload.Items.Count);

        Assert.Equal(seededIds[2], payload.Items[0].Id);
        Assert.Equal("Same timestamp later ID", payload.Items[0].Title);
        Assert.Equal("Should appear first.", payload.Items[0].Description);
        Assert.False(payload.Items[0].IsCompleted);
        Assert.Equal(sharedCreatedAt, payload.Items[0].CreatedAt);
        Assert.Equal(DateTimeKind.Utc, payload.Items[0].CreatedAt.Kind);
        Assert.Null(payload.Items[0].Deadline);

        Assert.Equal(seededIds[1], payload.Items[1].Id);
        Assert.Equal("Same timestamp earlier ID", payload.Items[1].Title);
        Assert.Equal(string.Empty, payload.Items[1].Description);
        Assert.False(payload.Items[1].IsCompleted);
        Assert.Equal(sharedCreatedAt, payload.Items[1].CreatedAt);
        Assert.Equal(deadline, payload.Items[1].Deadline);
        Assert.Equal(DateTimeKind.Utc, payload.Items[1].Deadline!.Value.Kind);

        Assert.Equal(seededIds[0], payload.Items[2].Id);
        Assert.Equal("Older todo", payload.Items[2].Title);
        Assert.Equal("Created first.", payload.Items[2].Description);
        Assert.True(payload.Items[2].IsCompleted);
        Assert.Equal(olderCreatedAt, payload.Items[2].CreatedAt);
        Assert.Null(payload.Items[2].Deadline);
    }

    [Fact]
    public async Task GetById_WhenTodoExists_ReturnsOkWithPersistedFields()
    {
        using var factory = CreateFactory("detail-persisted.db");
        var createdAt = new DateTime(2026, 12, 13, 11, 15, 0, DateTimeKind.Utc);
        var deadline = new DateTime(2026, 12, 21, 18, 45, 0, DateTimeKind.Utc);

        var seededIds = await SeedTodosAsync(
            factory,
            new Todo
            {
                Title = "Inspect detail endpoint",
                Description = "Verify all fields are returned.",
                IsCompleted = true,
                CreatedAt = createdAt,
                Deadline = deadline
            });

        using var client = factory.CreateClient();
        using var response = await client.GetAsync(TodoApiRoutes.TodoById(seededIds[0]));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var rawJson = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(rawJson);
        Assert.Equal(seededIds[0], document.RootElement.GetProperty("id").GetInt32());
        Assert.Equal("Inspect detail endpoint", document.RootElement.GetProperty("title").GetString());
        Assert.Equal("Verify all fields are returned.", document.RootElement.GetProperty("description").GetString());
        Assert.True(document.RootElement.GetProperty("isCompleted").GetBoolean());
        Assert.EndsWith("Z", document.RootElement.GetProperty("createdAt").GetString(), StringComparison.Ordinal);
        Assert.EndsWith("Z", document.RootElement.GetProperty("deadline").GetString(), StringComparison.Ordinal);

        var payload = JsonSerializer.Deserialize<TodoItemDto>(rawJson, TodoJsonOptions.CreateDefault());
        Assert.NotNull(payload);
        Assert.Equal(seededIds[0], payload.Id);
        Assert.Equal("Inspect detail endpoint", payload.Title);
        Assert.Equal("Verify all fields are returned.", payload.Description);
        Assert.True(payload.IsCompleted);
        Assert.Equal(createdAt, payload.CreatedAt);
        Assert.Equal(DateTimeKind.Utc, payload.CreatedAt.Kind);
        Assert.Equal(deadline, payload.Deadline);
        Assert.Equal(DateTimeKind.Utc, payload.Deadline!.Value.Kind);
    }

    [Theory]
    [InlineData(9999)]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task GetById_WhenIdDoesNotExistOrIsOutOfRange_ReturnsNotFound(int missingId)
    {
        using var factory = CreateFactory($"missing-id-{missingId}.db");
        await SeedTodosAsync(
            factory,
            new Todo
            {
                Title = "Existing item",
                Description = "Only item in database.",
                IsCompleted = false,
                CreatedAt = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc),
                Deadline = null
            });

        using var client = factory.CreateClient();
        using var response = await client.GetAsync(TodoApiRoutes.TodoById(missingId));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetById_WhenIdIsNonNumeric_ReturnsNotFound()
    {
        using var factory = CreateFactory("non-numeric-id.db");
        using var client = factory.CreateClient();

        using var response = await client.GetAsync($"{TodoApiRoutes.Todos}/not-an-int");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task ReadEndpoints_ReturnPersistedTodosAcrossHostRestart()
    {
        var dbPath = Path.Combine(_tempDirectory, "restart-read.db");
        var connectionString = $"Data Source={dbPath}";
        var createdAt = new DateTime(2026, 12, 13, 14, 0, 0, DateTimeKind.Utc);
        var deadline = new DateTime(2026, 12, 22, 9, 0, 0, DateTimeKind.Utc);
        int persistedId;

        using (var initialHost = new SqliteWebApplicationFactory(connectionString))
        {
            var seededIds = await SeedTodosAsync(
                initialHost,
                new Todo
                {
                    Title = "Persist across restart",
                    Description = "Readable after host restart.",
                    IsCompleted = false,
                    CreatedAt = createdAt,
                    Deadline = deadline
                });
            persistedId = seededIds[0];
        }

        SqliteConnection.ClearAllPools();

        using var restartedHost = new SqliteWebApplicationFactory(connectionString);
        using var client = restartedHost.CreateClient();

        using var listResponse = await client.GetAsync(TodoApiRoutes.Todos);
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var listPayload = await listResponse.Content.ReadFromJsonAsync<TodoListResponse>(TodoJsonOptions.CreateDefault());
        Assert.NotNull(listPayload);
        Assert.Equal(1, listPayload.TotalCount);
        Assert.Single(listPayload.Items);
        Assert.Equal(persistedId, listPayload.Items[0].Id);
        Assert.Equal("Persist across restart", listPayload.Items[0].Title);

        using var detailResponse = await client.GetAsync(TodoApiRoutes.TodoById(persistedId));
        Assert.Equal(HttpStatusCode.OK, detailResponse.StatusCode);
        var detailPayload = await detailResponse.Content.ReadFromJsonAsync<TodoItemDto>(TodoJsonOptions.CreateDefault());
        Assert.NotNull(detailPayload);
        Assert.Equal(persistedId, detailPayload.Id);
        Assert.Equal("Persist across restart", detailPayload.Title);
        Assert.Equal("Readable after host restart.", detailPayload.Description);
        Assert.False(detailPayload.IsCompleted);
        Assert.Equal(createdAt, detailPayload.CreatedAt);
        Assert.Equal(deadline, detailPayload.Deadline);
    }

    [Fact]
    public async Task GetAll_WithSearchQuery_FiltersByTitleCaseInsensitively()
    {
        using var factory = CreateFactory("search-title.db");
        var baseTime = new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);

        await SeedTodosAsync(
            factory,
            new Todo
            {
                Title = "Buy groceries",
                Description = "Milk and bread",
                IsCompleted = false,
                CreatedAt = baseTime,
                Deadline = null
            },
            new Todo
            {
                Title = "Review GROCERY receipt",
                Description = "Check totals",
                IsCompleted = true,
                CreatedAt = baseTime.AddMinutes(1),
                Deadline = null
            },
            new Todo
            {
                Title = "Write unit tests",
                Description = "Cover groceries scenario",
                IsCompleted = false,
                CreatedAt = baseTime.AddMinutes(2),
                Deadline = null
            });

        using var client = factory.CreateClient();
        using var response = await client.GetAsync($"{TodoApiRoutes.Todos}?search=grocer");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var payload = await response.Content.ReadFromJsonAsync<TodoListResponse>(TodoJsonOptions.CreateDefault());
        Assert.NotNull(payload);
        Assert.Equal(2, payload.TotalCount);
        Assert.Equal(2, payload.Items.Count);
        Assert.Equal("Review GROCERY receipt", payload.Items[0].Title);
        Assert.Equal("Buy groceries", payload.Items[1].Title);
    }

    [Theory]
    [InlineData("active", new[] { "Active task" })]
    [InlineData("completed", new[] { "Completed task" })]
    [InlineData("all", new[] { "Completed task", "Active task" })]
    public async Task GetAll_WithStatusFilter_ReturnsMatchingTodos(string status, string[] expectedTitles)
    {
        using var factory = CreateFactory($"status-filter-{status}.db");
        var baseTime = new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);

        await SeedTodosAsync(
            factory,
            new Todo
            {
                Title = "Active task",
                Description = string.Empty,
                IsCompleted = false,
                CreatedAt = baseTime,
                Deadline = null
            },
            new Todo
            {
                Title = "Completed task",
                Description = string.Empty,
                IsCompleted = true,
                CreatedAt = baseTime.AddMinutes(1),
                Deadline = null
            });

        using var client = factory.CreateClient();
        using var response = await client.GetAsync($"{TodoApiRoutes.Todos}?status={status}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var payload = await response.Content.ReadFromJsonAsync<TodoListResponse>(TodoJsonOptions.CreateDefault());
        Assert.NotNull(payload);
        Assert.Equal(expectedTitles.Length, payload.TotalCount);
        Assert.Equal(expectedTitles, payload.Items.Select(item => item.Title).ToArray());
    }

    [Fact]
    public async Task GetAll_WithSearchAndStatusCombined_AppliesBothFilters()
    {
        using var factory = CreateFactory("combined-search-status.db");
        var baseTime = new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);

        await SeedTodosAsync(
            factory,
            new Todo
            {
                Title = "Deploy API",
                Description = "Active deployment",
                IsCompleted = false,
                CreatedAt = baseTime,
                Deadline = null
            },
            new Todo
            {
                Title = "Deploy UI",
                Description = "Completed deployment",
                IsCompleted = true,
                CreatedAt = baseTime.AddMinutes(1),
                Deadline = null
            },
            new Todo
            {
                Title = "Write docs",
                Description = "Active docs",
                IsCompleted = false,
                CreatedAt = baseTime.AddMinutes(2),
                Deadline = null
            });

        using var client = factory.CreateClient();
        using var response = await client.GetAsync($"{TodoApiRoutes.Todos}?search=deploy&status=active");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var payload = await response.Content.ReadFromJsonAsync<TodoListResponse>(TodoJsonOptions.CreateDefault());
        Assert.NotNull(payload);
        Assert.Equal(1, payload.TotalCount);
        var item = Assert.Single(payload.Items);
        Assert.Equal("Deploy API", item.Title);
        Assert.False(item.IsCompleted);
    }

    [Fact]
    public void Services_ResolveTodoReadService()
    {
        using var factory = CreateFactory("di-check.db");
        using var scope = factory.Services.CreateScope();

        var readService = scope.ServiceProvider.GetService<ITodoReadService>();

        Assert.NotNull(readService);
        Assert.IsType<TodoReadService>(readService);
    }

    [Theory]
    [InlineData("low", new[] { "Low task" })]
    [InlineData("medium", new[] { "Medium task" })]
    [InlineData("high", new[] { "High task" })]
    [InlineData("all", new[] { "High task", "Medium task", "Low task" })]
    public async Task GetAll_WithPriorityFilter_ReturnsMatchingTodos(string priority, string[] expectedTitles)
    {
        using var factory = CreateFactory($"priority-filter-{priority}.db");
        var baseTime = new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);

        await SeedTodosAsync(
            factory,
            new Todo
            {
                Title = "Low task",
                Description = string.Empty,
                IsCompleted = false,
                CreatedAt = baseTime,
                Priority = TodoPriority.Low
            },
            new Todo
            {
                Title = "Medium task",
                Description = string.Empty,
                IsCompleted = false,
                CreatedAt = baseTime.AddMinutes(1),
                Priority = TodoPriority.Medium
            },
            new Todo
            {
                Title = "High task",
                Description = string.Empty,
                IsCompleted = true,
                CreatedAt = baseTime.AddMinutes(2),
                Priority = TodoPriority.High
            });

        using var client = factory.CreateClient();
        using var response = await client.GetAsync($"{TodoApiRoutes.Todos}?priority={priority}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var payload = await response.Content.ReadFromJsonAsync<TodoListResponse>(TodoJsonOptions.CreateDefault());
        Assert.NotNull(payload);
        Assert.Equal(expectedTitles.Length, payload.TotalCount);
        Assert.Equal(expectedTitles, payload.Items.Select(item => item.Title).ToArray());
    }

    [Fact]
    public async Task GetAll_WithPrioritySearchStatusAndSortingCombined_ReturnsExpectedOrderAndMatches()
    {
        using var factory = CreateFactory("combined-priority-sort.db");
        var baseTime = new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);

        await SeedTodosAsync(
            factory,
            new Todo
            {
                Title = "Audit API low",
                Description = string.Empty,
                IsCompleted = false,
                CreatedAt = baseTime,
                Priority = TodoPriority.Low
            },
            new Todo
            {
                Title = "Audit API high",
                Description = string.Empty,
                IsCompleted = false,
                CreatedAt = baseTime.AddMinutes(1),
                Priority = TodoPriority.High
            },
            new Todo
            {
                Title = "Audit API medium",
                Description = string.Empty,
                IsCompleted = false,
                CreatedAt = baseTime.AddMinutes(2),
                Priority = TodoPriority.Medium
            },
            new Todo
            {
                Title = "Audit API completed high",
                Description = string.Empty,
                IsCompleted = true,
                CreatedAt = baseTime.AddMinutes(3),
                Priority = TodoPriority.High
            });

        using var client = factory.CreateClient();

        using var sortedDescResponse = await client.GetAsync(
            $"{TodoApiRoutes.Todos}?search=audit&status=active&sortBy=priority&sortDirection=desc");
        Assert.Equal(HttpStatusCode.OK, sortedDescResponse.StatusCode);

        var sortedDesc = await sortedDescResponse.Content.ReadFromJsonAsync<TodoListResponse>(TodoJsonOptions.CreateDefault());
        Assert.NotNull(sortedDesc);
        Assert.Equal(
            new[] { "Audit API high", "Audit API medium", "Audit API low" },
            sortedDesc.Items.Select(item => item.Title).ToArray());

        using var sortedAscResponse = await client.GetAsync(
            $"{TodoApiRoutes.Todos}?search=audit&status=active&sortBy=priority&sortDirection=asc");
        Assert.Equal(HttpStatusCode.OK, sortedAscResponse.StatusCode);

        var sortedAsc = await sortedAscResponse.Content.ReadFromJsonAsync<TodoListResponse>(TodoJsonOptions.CreateDefault());
        Assert.NotNull(sortedAsc);
        Assert.Equal(
            new[] { "Audit API low", "Audit API medium", "Audit API high" },
            sortedAsc.Items.Select(item => item.Title).ToArray());

        using var filteredResponse = await client.GetAsync(
            $"{TodoApiRoutes.Todos}?search=audit&status=active&priority=high");
        Assert.Equal(HttpStatusCode.OK, filteredResponse.StatusCode);

        var filtered = await filteredResponse.Content.ReadFromJsonAsync<TodoListResponse>(TodoJsonOptions.CreateDefault());
        Assert.NotNull(filtered);
        var match = Assert.Single(filtered.Items);
        Assert.Equal("Audit API high", match.Title);
        Assert.Equal(TodoPriority.High, match.Priority);
    }

    [Fact]
    public async Task GetAll_WithInvalidPriorityQuery_ReturnsBadRequest()
    {
        using var factory = CreateFactory("invalid-priority-query.db");
        using var client = factory.CreateClient();

        using var response = await client.GetAsync($"{TodoApiRoutes.Todos}?priority=urgent");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private SqliteWebApplicationFactory CreateFactory(string databaseFileName)
    {
        var dbPath = Path.Combine(_tempDirectory, databaseFileName);
        return new SqliteWebApplicationFactory($"Data Source={dbPath}");
    }

    private static async Task<int[]> SeedTodosAsync(
        WebApplicationFactory<Program> factory,
        params Todo[] todos)
    {
        using var scope = factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<TodoDbContext>();

        dbContext.Todos.AddRange(todos);
        await dbContext.SaveChangesAsync();

        return todos.Select(todo => todo.Id).ToArray();
    }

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
