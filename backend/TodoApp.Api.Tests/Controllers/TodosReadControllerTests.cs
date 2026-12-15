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
using Microsoft.Extensions.DependencyInjection.Extensions;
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
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(factory);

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
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(factory);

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
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(factory);
        var sharedCreatedAt = new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);
        var olderCreatedAt = new DateTime(2026, 12, 12, 9, 30, 0, DateTimeKind.Utc);
        var deadline = new DateTime(2026, 12, 20, 17, 0, 0, DateTimeKind.Utc);

        var seededIds = await SeedTodosAsync(
            factory,
            session.UserId,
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

        using var response = await session.Client.GetAsync(TodoApiRoutes.Todos);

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
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(factory);
        var createdAt = new DateTime(2026, 12, 13, 11, 15, 0, DateTimeKind.Utc);
        var deadline = new DateTime(2026, 12, 21, 18, 45, 0, DateTimeKind.Utc);

        var seededIds = await SeedTodosAsync(
            factory,
            session.UserId,
            new Todo
            {
                Title = "Inspect detail endpoint",
                Description = "Verify all fields are returned.",
                IsCompleted = true,
                CreatedAt = createdAt,
                Deadline = deadline
            });

        using var response = await session.Client.GetAsync(TodoApiRoutes.TodoById(seededIds[0]));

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
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(factory);
        await SeedTodosAsync(
            factory,
            session.UserId,
            new Todo
            {
                Title = "Existing item",
                Description = "Only item in database.",
                IsCompleted = false,
                CreatedAt = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc),
                Deadline = null
            });

        using var response = await session.Client.GetAsync(TodoApiRoutes.TodoById(missingId));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetById_WhenIdIsNonNumeric_ReturnsNotFound()
    {
        using var factory = CreateFactory("non-numeric-id.db");
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(factory);

        using var response = await client.GetAsync($"{TodoApiRoutes.Todos}/not-an-int");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task ReadEndpoints_ReturnPersistedTodosAcrossHostRestart()
    {
        var dbPath = Path.Combine(_tempDirectory, "restart-read.db");
        var connectionString = $"Data Source={dbPath}";
        var ownerEmail = $"restart-owner-{Guid.NewGuid():N}@example.com";
        var createdAt = new DateTime(2026, 12, 13, 14, 0, 0, DateTimeKind.Utc);
        var deadline = new DateTime(2026, 12, 22, 9, 0, 0, DateTimeKind.Utc);
        int persistedId;

        using (var initialHost = new SqliteWebApplicationFactory(connectionString))
        {
            using var initialSession = await TestAuthHelper.CreateAuthenticatedSessionAsync(initialHost, ownerEmail);
            var seededIds = await SeedTodosAsync(
                initialHost,
                initialSession.UserId,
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
        using var ownerSession = await TestAuthHelper.LoginAuthenticatedSessionAsync(restartedHost, ownerEmail);
        var client = ownerSession.Client;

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
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(factory);
        var baseTime = new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);

        await SeedTodosAsync(
            factory,
            session.UserId,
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

        using var response = await session.Client.GetAsync($"{TodoApiRoutes.Todos}?search=grocer");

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
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(factory);
        var baseTime = new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);

        await SeedTodosAsync(
            factory,
            session.UserId,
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

        using var response = await session.Client.GetAsync($"{TodoApiRoutes.Todos}?status={status}");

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
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(factory);
        var baseTime = new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);

        await SeedTodosAsync(
            factory,
            session.UserId,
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

        using var response = await session.Client.GetAsync($"{TodoApiRoutes.Todos}?search=deploy&status=active");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var payload = await response.Content.ReadFromJsonAsync<TodoListResponse>(TodoJsonOptions.CreateDefault());
        Assert.NotNull(payload);
        Assert.Equal(1, payload.TotalCount);
        var item = Assert.Single(payload.Items);
        Assert.Equal("Deploy API", item.Title);
        Assert.False(item.IsCompleted);
    }

    [Fact]
    public async Task GetAll_WithDeadlineHasDeadline_ExcludesTodosWithoutDeadlines()
    {
        using var factory = CreateFactory("deadline-has-deadline.db");
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(factory);
        var baseTime = new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);

        await SeedTodosAsync(
            factory,
            session.UserId,
            new Todo
            {
                Title = "Scheduled todo",
                Description = "Has deadline",
                IsCompleted = false,
                CreatedAt = baseTime,
                Deadline = new DateTime(2026, 12, 15, 14, 0, 0, DateTimeKind.Utc)
            },
            new Todo
            {
                Title = "Unscheduled todo",
                Description = "No deadline",
                IsCompleted = false,
                CreatedAt = baseTime.AddMinutes(1),
                Deadline = null
            });

        using var response = await session.Client.GetAsync($"{TodoApiRoutes.Todos}?deadline=hasDeadline");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var payload = await response.Content.ReadFromJsonAsync<TodoListResponse>(TodoJsonOptions.CreateDefault());
        Assert.NotNull(payload);
        Assert.Equal(1, payload.TotalCount);
        var item = Assert.Single(payload.Items);
        Assert.Equal("Scheduled todo", item.Title);
        Assert.NotNull(item.Deadline);
    }

    [Fact]
    public async Task GetAll_WithDeadlineRange_ReturnsInclusiveMatchesAndExcludesNullDeadlines()
    {
        using var factory = CreateFactory("deadline-range.db");
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(factory);
        var baseTime = new DateTime(2026, 12, 10, 10, 0, 0, DateTimeKind.Utc);
        var rangeStart = new DateTime(2026, 12, 14, 0, 0, 0, DateTimeKind.Utc);
        var rangeEnd = new DateTime(2026, 12, 20, 23, 59, 59, 999, DateTimeKind.Utc);

        await SeedTodosAsync(
            factory,
            session.UserId,
            new Todo
            {
                Title = "Before range",
                Description = string.Empty,
                IsCompleted = false,
                CreatedAt = baseTime,
                Deadline = rangeStart.AddMilliseconds(-1)
            },
            new Todo
            {
                Title = "Exact start boundary",
                Description = string.Empty,
                IsCompleted = false,
                CreatedAt = baseTime.AddMinutes(1),
                Deadline = rangeStart
            },
            new Todo
            {
                Title = "Mid-week deadline",
                Description = string.Empty,
                IsCompleted = true,
                CreatedAt = baseTime.AddMinutes(2),
                Deadline = new DateTime(2026, 12, 17, 15, 30, 0, DateTimeKind.Utc)
            },
            new Todo
            {
                Title = "Exact end boundary",
                Description = string.Empty,
                IsCompleted = false,
                CreatedAt = baseTime.AddMinutes(3),
                Deadline = rangeEnd
            },
            new Todo
            {
                Title = "After range",
                Description = string.Empty,
                IsCompleted = false,
                CreatedAt = baseTime.AddMinutes(4),
                Deadline = new DateTime(2026, 12, 21, 0, 0, 0, DateTimeKind.Utc)
            },
            new Todo
            {
                Title = "No deadline item",
                Description = string.Empty,
                IsCompleted = false,
                CreatedAt = baseTime.AddMinutes(5),
                Deadline = null
            });

        var fromParam = Uri.EscapeDataString("2026-12-14T00:00:00.000Z");
        var toParam = Uri.EscapeDataString("2026-12-20T23:59:59.999Z");
        using var response = await session.Client.GetAsync(
            $"{TodoApiRoutes.Todos}?deadline=hasDeadline&deadlineFrom={fromParam}&deadlineTo={toParam}&sortBy=deadline&sortDirection=asc");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var payload = await response.Content.ReadFromJsonAsync<TodoListResponse>(TodoJsonOptions.CreateDefault());
        Assert.NotNull(payload);
        Assert.Equal(3, payload.TotalCount);
        Assert.Equal(
            new[] { "Exact start boundary", "Mid-week deadline", "Exact end boundary" },
            payload.Items.Select(item => item.Title).ToArray());
    }

    [Fact]
    public async Task GetAll_WithTimezoneOffsetDeadlineBounds_RespectsLocalTimezoneBoundaries()
    {
        using var factory = CreateFactory("deadline-timezone-bounds.db");
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(factory);
        var baseTime = new DateTime(2026, 12, 10, 10, 0, 0, DateTimeKind.Utc);

        // Local day 2026-12-14 in UTC-05:00 spans:
        //   2026-12-14T05:00:00Z .. 2026-12-15T04:59:59Z
        await SeedTodosAsync(
            factory,
            session.UserId,
            new Todo
            {
                Title = "Previous local day (23:59 UTC-5)",
                Description = string.Empty,
                IsCompleted = false,
                CreatedAt = baseTime,
                Deadline = new DateTime(2026, 12, 14, 4, 59, 59, DateTimeKind.Utc)
            },
            new Todo
            {
                Title = "Start of local day (00:00 UTC-5)",
                Description = string.Empty,
                IsCompleted = false,
                CreatedAt = baseTime.AddMinutes(1),
                Deadline = new DateTime(2026, 12, 14, 5, 0, 0, DateTimeKind.Utc)
            },
            new Todo
            {
                Title = "Late evening local day (23:30 UTC-5 -> next UTC day)",
                Description = string.Empty,
                IsCompleted = false,
                CreatedAt = baseTime.AddMinutes(2),
                Deadline = new DateTime(2026, 12, 15, 4, 30, 0, DateTimeKind.Utc)
            },
            new Todo
            {
                Title = "Next local day (00:00 UTC-5)",
                Description = string.Empty,
                IsCompleted = false,
                CreatedAt = baseTime.AddMinutes(3),
                Deadline = new DateTime(2026, 12, 15, 5, 0, 0, DateTimeKind.Utc)
            });

        var fromParam = Uri.EscapeDataString("2026-12-14T00:00:00-05:00");
        var toParam = Uri.EscapeDataString("2026-12-14T23:59:59-05:00");
        using var response = await session.Client.GetAsync(
            $"{TodoApiRoutes.Todos}?deadlineFrom={fromParam}&deadlineTo={toParam}&sortBy=deadline&sortDirection=asc");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var payload = await response.Content.ReadFromJsonAsync<TodoListResponse>(TodoJsonOptions.CreateDefault());
        Assert.NotNull(payload);
        Assert.Equal(2, payload.TotalCount);
        Assert.Equal(
            new[]
            {
                "Start of local day (00:00 UTC-5)",
                "Late evening local day (23:30 UTC-5 -> next UTC day)"
            },
            payload.Items.Select(item => item.Title).ToArray());
    }

    [Theory]
    [InlineData("deadlineFrom=2026-12-20T00:00:00Z&deadlineTo=2026-12-14T00:00:00Z")]
    [InlineData("deadlineFrom=2026-12-14T00:00:00")]
    [InlineData("deadlineTo=2026-12-20")]
    public async Task GetAll_WithInvalidDeadlineRangeOrNaiveTimestamp_ReturnsBadRequest(string queryString)
    {
        using var factory = CreateFactory($"invalid-deadline-query-{Guid.NewGuid():N}.db");
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(factory);

        using var response = await client.GetAsync($"{TodoApiRoutes.Todos}?{queryString}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetAll_WithDeadlineStatusFilters_EvaluatesAgainstUtcTimeProvider()
    {
        var fixedNow = new DateTimeOffset(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);
        using var factory = CreateFactory("deadline-status-filter.db", new FixedTimeProvider(fixedNow));
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(factory);

        await SeedTodosAsync(
            factory,
            session.UserId,
            new Todo
            {
                Title = "Overdue active",
                Description = string.Empty,
                IsCompleted = false,
                CreatedAt = fixedNow.UtcDateTime.AddDays(-2),
                Deadline = fixedNow.UtcDateTime.AddHours(-1)
            },
            new Todo
            {
                Title = "Completed past deadline",
                Description = string.Empty,
                IsCompleted = true,
                CreatedAt = fixedNow.UtcDateTime.AddDays(-2),
                Deadline = fixedNow.UtcDateTime.AddHours(-2)
            },
            new Todo
            {
                Title = "Due today active",
                Description = string.Empty,
                IsCompleted = false,
                CreatedAt = fixedNow.UtcDateTime.AddDays(-1),
                Deadline = fixedNow.UtcDateTime.AddHours(3)
            },
            new Todo
            {
                Title = "Upcoming active",
                Description = string.Empty,
                IsCompleted = false,
                CreatedAt = fixedNow.UtcDateTime.AddDays(-1),
                Deadline = fixedNow.UtcDateTime.AddDays(2)
            },
            new Todo
            {
                Title = "No deadline",
                Description = string.Empty,
                IsCompleted = false,
                CreatedAt = fixedNow.UtcDateTime,
                Deadline = null
            });

        var client = session.Client;

        var overduePayload = await client.GetFromJsonAsync<TodoListResponse>(
            $"{TodoApiRoutes.Todos}?deadline=overdue",
            TodoJsonOptions.CreateDefault());
        Assert.NotNull(overduePayload);
        Assert.Equal(new[] { "Overdue active" }, overduePayload.Items.Select(i => i.Title).ToArray());

        var dueTodayPayload = await client.GetFromJsonAsync<TodoListResponse>(
            $"{TodoApiRoutes.Todos}?deadline=dueToday",
            TodoJsonOptions.CreateDefault());
        Assert.NotNull(dueTodayPayload);
        Assert.Equal(new[] { "Due today active" }, dueTodayPayload.Items.Select(i => i.Title).ToArray());

        var upcomingPayload = await client.GetFromJsonAsync<TodoListResponse>(
            $"{TodoApiRoutes.Todos}?deadline=upcoming",
            TodoJsonOptions.CreateDefault());
        Assert.NotNull(upcomingPayload);
        Assert.Equal(new[] { "Upcoming active" }, upcomingPayload.Items.Select(i => i.Title).ToArray());

        var nonePayload = await client.GetFromJsonAsync<TodoListResponse>(
            $"{TodoApiRoutes.Todos}?deadline=none",
            TodoJsonOptions.CreateDefault());
        Assert.NotNull(nonePayload);
        Assert.Equal(new[] { "No deadline" }, nonePayload.Items.Select(i => i.Title).ToArray());
    }

    [Fact]
    public async Task GetAll_WithSortByDeadline_OrdersByDeadlineAndPlacesNullDeadlinesLast()
    {
        using var factory = CreateFactory("sort-by-deadline.db");
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(factory);
        var baseTime = new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);

        await SeedTodosAsync(
            factory,
            session.UserId,
            new Todo
            {
                Title = "Later deadline",
                Description = string.Empty,
                IsCompleted = false,
                CreatedAt = baseTime,
                Deadline = new DateTime(2026, 12, 22, 10, 0, 0, DateTimeKind.Utc)
            },
            new Todo
            {
                Title = "No deadline",
                Description = string.Empty,
                IsCompleted = false,
                CreatedAt = baseTime.AddMinutes(5),
                Deadline = null
            },
            new Todo
            {
                Title = "Earlier deadline",
                Description = string.Empty,
                IsCompleted = false,
                CreatedAt = baseTime.AddMinutes(1),
                Deadline = new DateTime(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc)
            });

        var client = session.Client;

        var ascPayload = await client.GetFromJsonAsync<TodoListResponse>(
            $"{TodoApiRoutes.Todos}?sortBy=deadline&sortDirection=asc",
            TodoJsonOptions.CreateDefault());
        Assert.NotNull(ascPayload);
        Assert.Equal(
            new[] { "Earlier deadline", "Later deadline", "No deadline" },
            ascPayload.Items.Select(i => i.Title).ToArray());

        var descPayload = await client.GetFromJsonAsync<TodoListResponse>(
            $"{TodoApiRoutes.Todos}?sortBy=deadline&sortDirection=desc",
            TodoJsonOptions.CreateDefault());
        Assert.NotNull(descPayload);
        Assert.Equal(
            new[] { "Later deadline", "Earlier deadline", "No deadline" },
            descPayload.Items.Select(i => i.Title).ToArray());
    }

    [Fact]
    public async Task CalendarFlow_CreateAndEditDeadline_UpdatesCalendarQueryRangesAndList()
    {
        using var factory = CreateFactory("calendar-create-edit.db");
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(factory);
        var jsonOptions = TodoJsonOptions.CreateDefault();

        var createRequest = new CreateTodoRequest
        {
            Title = "Sprint demo",
            Description = "Scheduled from calendar",
            Deadline = new DateTime(2026, 12, 16, 15, 0, 0, DateTimeKind.Utc)
        };

        using var createResponse = await client.PostAsJsonAsync(TodoApiRoutes.Todos, createRequest, jsonOptions);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var created = await createResponse.Content.ReadFromJsonAsync<TodoItemDto>(jsonOptions);
        Assert.NotNull(created);

        var weekOneFrom = Uri.EscapeDataString("2026-12-14T00:00:00.000Z");
        var weekOneTo = Uri.EscapeDataString("2026-12-20T23:59:59.999Z");
        var weekTwoFrom = Uri.EscapeDataString("2026-12-21T00:00:00.000Z");
        var weekTwoTo = Uri.EscapeDataString("2026-12-27T23:59:59.999Z");

        var initialWeekOne = await client.GetFromJsonAsync<TodoListResponse>(
            $"{TodoApiRoutes.Todos}?deadline=hasDeadline&deadlineFrom={weekOneFrom}&deadlineTo={weekOneTo}",
            jsonOptions);
        Assert.NotNull(initialWeekOne);
        Assert.Single(initialWeekOne.Items, item => item.Id == created.Id);

        var updateRequest = new UpdateTodoRequest
        {
            Title = "Rescheduled sprint demo",
            Description = "Moved to next week",
            IsCompleted = false,
            Deadline = new DateTime(2026, 12, 23, 16, 30, 0, DateTimeKind.Utc)
        };

        using var updateResponse = await client.PutAsJsonAsync(TodoApiRoutes.TodoById(created.Id), updateRequest, jsonOptions);
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);

        var updatedWeekOne = await client.GetFromJsonAsync<TodoListResponse>(
            $"{TodoApiRoutes.Todos}?deadline=hasDeadline&deadlineFrom={weekOneFrom}&deadlineTo={weekOneTo}",
            jsonOptions);
        Assert.NotNull(updatedWeekOne);
        Assert.Empty(updatedWeekOne.Items);

        var updatedWeekTwo = await client.GetFromJsonAsync<TodoListResponse>(
            $"{TodoApiRoutes.Todos}?deadline=hasDeadline&deadlineFrom={weekTwoFrom}&deadlineTo={weekTwoTo}",
            jsonOptions);
        Assert.NotNull(updatedWeekTwo);
        var rescheduled = Assert.Single(updatedWeekTwo.Items);
        Assert.Equal("Rescheduled sprint demo", rescheduled.Title);
        Assert.Equal(new DateTime(2026, 12, 23, 16, 30, 0, DateTimeKind.Utc), rescheduled.Deadline);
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
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(factory);
        var baseTime = new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);

        await SeedTodosAsync(
            factory,
            session.UserId,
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

        using var response = await session.Client.GetAsync($"{TodoApiRoutes.Todos}?priority={priority}");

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
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(factory);
        var baseTime = new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);

        await SeedTodosAsync(
            factory,
            session.UserId,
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

        var client = session.Client;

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
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(factory);

        using var response = await client.GetAsync($"{TodoApiRoutes.Todos}?priority=urgent");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private SqliteWebApplicationFactory CreateFactory(string databaseFileName, TimeProvider? timeProvider = null)
    {
        var dbPath = Path.Combine(_tempDirectory, databaseFileName);
        return new SqliteWebApplicationFactory($"Data Source={dbPath}", timeProvider);
    }

    private static async Task<int[]> SeedTodosAsync(
        WebApplicationFactory<Program> factory,
        string userId,
        params Todo[] todos)
    {
        using var scope = factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<TodoDbContext>();

        foreach (var todo in todos)
        {
            todo.UserId = userId;
        }

        dbContext.Todos.AddRange(todos);
        await dbContext.SaveChangesAsync();

        return todos.Select(todo => todo.Id).ToArray();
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

    private sealed class SqliteWebApplicationFactory : WebApplicationFactory<Program>
    {
        private readonly string _connectionString;
        private readonly TimeProvider? _timeProvider;

        public SqliteWebApplicationFactory(string connectionString, TimeProvider? timeProvider = null)
        {
            _connectionString = connectionString;
            _timeProvider = timeProvider;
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

            if (_timeProvider is not null)
            {
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<TimeProvider>();
                    services.AddSingleton(_timeProvider);
                });
            }
        }
    }
}
