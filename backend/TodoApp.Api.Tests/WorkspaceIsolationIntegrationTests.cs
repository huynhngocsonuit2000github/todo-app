using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using TodoApp.Api.Contracts;
using TodoApp.Api.Persistence;
using Xunit;

namespace TodoApp.Api.Tests;

/// <summary>
/// Two-user end-to-end security and functional isolation tests verifying private workspaces,
/// IDOR prevention, cross-owner relation rejection, statistics/filter scoping, and unauthenticated access checks.
/// </summary>
public sealed class WorkspaceIsolationIntegrationTests : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = TodoJsonOptions.CreateDefault();
    private readonly string _tempDirectory;

    public WorkspaceIsolationIntegrationTests()
    {
        _tempDirectory = Path.Combine(
            Path.GetTempPath(),
            $"todoapp-isolation-tests-{Guid.NewGuid():N}");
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
    public async Task NewAccounts_StartWithEmptyPrivateWorkspaces_AndHealthRemainsPublicWithoutUserData()
    {
        using var factory = CreateFactory("empty-workspaces.db");
        using var anonClient = factory.CreateClient();

        // Health probes stay anonymous and contain no user data
        using var plainHealth = await anonClient.GetAsync(TodoApiRoutes.HealthPlain);
        Assert.Equal(HttpStatusCode.OK, plainHealth.StatusCode);
        Assert.Equal("Healthy", await plainHealth.Content.ReadAsStringAsync());

        using var apiHealth = await anonClient.GetAsync(TodoApiRoutes.Health);
        Assert.Equal(HttpStatusCode.OK, apiHealth.StatusCode);
        var healthBody = await apiHealth.Content.ReadAsStringAsync();
        Assert.DoesNotContain("todos", healthBody, StringComparison.OrdinalIgnoreCase);

        // Unauthenticated workspace endpoints reject access
        var protectedRoutes = new[]
        {
            TodoApiRoutes.Todos,
            TodoApiRoutes.TodoById(1),
            TodoApiRoutes.Statistics,
            TodoApiRoutes.Categories,
            TodoApiRoutes.Tags,
            "/api/todos/1/subtasks"
        };
        foreach (var route in protectedRoutes)
        {
            using var res = await anonClient.GetAsync(route);
            Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        }

        // User A creates private workspace data
        using var userA = await TestAuthHelper.CreateAuthenticatedSessionAsync(factory, "user-a@example.com");
        var createdCatRes = await userA.Client.PostAsJsonAsync(
            TodoApiRoutes.Categories,
            new CreateCategoryRequest { Name = "Private A", Color = "#3b82f6" },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, createdCatRes.StatusCode);

        var createdTodoRes = await userA.Client.PostAsJsonAsync(
            TodoApiRoutes.Todos,
            new CreateTodoRequest { Title = "User A Secret Task" },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, createdTodoRes.StatusCode);

        // Newly registered User B starts with a completely empty private workspace
        using var userB = await TestAuthHelper.CreateAuthenticatedSessionAsync(factory, "user-b@example.com");

        var bTodos = await userB.Client.GetFromJsonAsync<TodoListResponse>(TodoApiRoutes.Todos, JsonOptions);
        Assert.NotNull(bTodos);
        Assert.Equal(0, bTodos.TotalCount);
        Assert.Empty(bTodos.Items);

        var bCategories = await userB.Client.GetFromJsonAsync<List<CategoryDto>>(TodoApiRoutes.Categories, JsonOptions);
        Assert.NotNull(bCategories);
        Assert.Empty(bCategories);

        var bTags = await userB.Client.GetFromJsonAsync<List<TagDto>>(TodoApiRoutes.Tags, JsonOptions);
        Assert.NotNull(bTags);
        Assert.Empty(bTags);

        var bStats = await userB.Client.GetFromJsonAsync<TodoStatisticsDto>(TodoApiRoutes.Statistics, JsonOptions);
        Assert.NotNull(bStats);
        Assert.Equal(0, bStats.TotalCount);
        Assert.Equal(0, bStats.CompletedCount);
        Assert.Equal(0, bStats.ActiveCount);
    }

    [Fact]
    public async Task TwoUsers_CannotViewModifyDeleteCompleteOrInferEachOthersTodosSubtasksCategoriesTagsOrStats()
    {
        using var factory = CreateFactory("two-user-isolation.db");
        using var userA = await TestAuthHelper.CreateAuthenticatedSessionAsync(factory, "alice@example.com");
        using var userB = await TestAuthHelper.CreateAuthenticatedSessionAsync(factory, "bob@example.com");

        // User A creates category, tag, todo, and subtask
        var catARes = await userA.Client.PostAsJsonAsync(
            TodoApiRoutes.Categories,
            new CreateCategoryRequest { Name = "Work", Color = "#2563eb" },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, catARes.StatusCode);
        var catA = await catARes.Content.ReadFromJsonAsync<CategoryDto>(JsonOptions);
        Assert.NotNull(catA);

        var tagARes = await userA.Client.PostAsJsonAsync(
            TodoApiRoutes.Tags,
            new CreateTagRequest { Name = "Urgent", Color = "#dc2626" },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, tagARes.StatusCode);
        var tagA = await tagARes.Content.ReadFromJsonAsync<TagDto>(JsonOptions);
        Assert.NotNull(tagA);

        var deadlineA = new DateTime(2026, 12, 20, 15, 0, 0, DateTimeKind.Utc);
        var todoARes = await userA.Client.PostAsJsonAsync(
            TodoApiRoutes.Todos,
            new CreateTodoRequest
            {
                Title = "Alice confidential project",
                Description = "Top secret description",
                Deadline = deadlineA,
                Priority = TodoPriority.High,
                Status = TodoStatus.InProgress,
                CategoryId = catA.Id,
                TagIds = new[] { tagA.Id }
            },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, todoARes.StatusCode);
        var todoA = await todoARes.Content.ReadFromJsonAsync<TodoItemDto>(JsonOptions);
        Assert.NotNull(todoA);

        var subtaskARes = await userA.Client.PostAsJsonAsync(
            $"/api/todos/{todoA.Id}/subtasks",
            new CreateSubtaskRequest { Title = "Alice subtask" },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, subtaskARes.StatusCode);
        var subtaskA = await subtaskARes.Content.ReadFromJsonAsync<SubtaskItemDto>(JsonOptions);
        Assert.NotNull(subtaskA);

        // User B can independently create a category and tag with the exact same names ("Work", "Urgent")
        var catBRes = await userB.Client.PostAsJsonAsync(
            TodoApiRoutes.Categories,
            new CreateCategoryRequest { Name = "Work", Color = "#10b981" },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, catBRes.StatusCode);
        var catB = await catBRes.Content.ReadFromJsonAsync<CategoryDto>(JsonOptions);
        Assert.NotNull(catB);
        Assert.NotEqual(catA.Id, catB.Id);

        var tagBRes = await userB.Client.PostAsJsonAsync(
            TodoApiRoutes.Tags,
            new CreateTagRequest { Name = "Urgent", Color = "#f59e0b" },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, tagBRes.StatusCode);
        var tagB = await tagBRes.Content.ReadFromJsonAsync<TagDto>(JsonOptions);
        Assert.NotNull(tagB);

        // User B creates their own completed todo
        var todoBRes = await userB.Client.PostAsJsonAsync(
            TodoApiRoutes.Todos,
            new CreateTodoRequest
            {
                Title = "Bob personal task",
                Status = TodoStatus.Done,
                Priority = TodoPriority.Low,
                CategoryId = catB.Id,
                TagIds = new[] { tagB.Id }
            },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, todoBRes.StatusCode);
        var todoB = await todoBRes.Content.ReadFromJsonAsync<TodoItemDto>(JsonOptions);
        Assert.NotNull(todoB);

        // 1. User B cannot view User A's todo via list, search, priority, deadline/calendar, categoryId, or tagId filters
        var filterQueries = new[]
        {
            $"{TodoApiRoutes.Todos}?search=confidential",
            $"{TodoApiRoutes.Todos}?priority=high",
            $"{TodoApiRoutes.Todos}?deadline=hasDeadline&deadlineFrom=2026-12-01T00:00:00Z&deadlineTo=2026-12-31T23:59:59Z",
            $"{TodoApiRoutes.Todos}?categoryId={catA.Id}",
            $"{TodoApiRoutes.Todos}?tagId={tagA.Id}"
        };
        foreach (var queryUrl in filterQueries)
        {
            var res = await userB.Client.GetFromJsonAsync<TodoListResponse>(queryUrl, JsonOptions);
            Assert.NotNull(res);
            Assert.Empty(res.Items);
            Assert.Equal(0, res.TotalCount);
        }

        // 2. IDOR checks on User A's todo (GET, PUT, DELETE, PATCH completion, PATCH status)
        using (var getA = await userB.Client.GetAsync(TodoApiRoutes.TodoById(todoA.Id)))
        {
            Assert.Equal(HttpStatusCode.NotFound, getA.StatusCode);
        }

        using (var putA = await userB.Client.PutAsJsonAsync(
                   TodoApiRoutes.TodoById(todoA.Id),
                   new UpdateTodoRequest { Title = "Tampered", IsCompleted = true },
                   JsonOptions))
        {
            Assert.Equal(HttpStatusCode.NotFound, putA.StatusCode);
        }

        using (var deleteA = await userB.Client.DeleteAsync(TodoApiRoutes.TodoById(todoA.Id)))
        {
            Assert.Equal(HttpStatusCode.NotFound, deleteA.StatusCode);
        }

        using (var completeA = await userB.Client.PatchAsJsonAsync(
                   TodoApiRoutes.TodoCompletion(todoA.Id),
                   new UpdateTodoCompletionRequest { IsCompleted = true },
                   JsonOptions))
        {
            Assert.Equal(HttpStatusCode.NotFound, completeA.StatusCode);
        }

        using (var statusA = await userB.Client.PatchAsJsonAsync(
                   TodoApiRoutes.TodoStatus(todoA.Id),
                   new UpdateTodoStatusRequest { Status = TodoStatus.Done },
                   JsonOptions))
        {
            Assert.Equal(HttpStatusCode.NotFound, statusA.StatusCode);
        }

        // 3. IDOR checks on User A's subtasks
        using (var getSubtasks = await userB.Client.GetAsync($"/api/todos/{todoA.Id}/subtasks"))
        {
            Assert.Equal(HttpStatusCode.NotFound, getSubtasks.StatusCode);
        }

        using (var createSubtask = await userB.Client.PostAsJsonAsync(
                   $"/api/todos/{todoA.Id}/subtasks",
                   new CreateSubtaskRequest { Title = "Injected subtask" },
                   JsonOptions))
        {
            Assert.Equal(HttpStatusCode.NotFound, createSubtask.StatusCode);
        }

        using (var updateSubtask = await userB.Client.PutAsJsonAsync(
                   $"/api/todos/{todoA.Id}/subtasks/{subtaskA.Id}",
                   new UpdateSubtaskRequest { Title = "Tampered", IsCompleted = true },
                   JsonOptions))
        {
            Assert.Equal(HttpStatusCode.NotFound, updateSubtask.StatusCode);
        }

        using (var patchSubtask = await userB.Client.PatchAsJsonAsync(
                   $"/api/todos/{todoA.Id}/subtasks/{subtaskA.Id}/completion",
                   new UpdateSubtaskCompletionRequest { IsCompleted = true },
                   JsonOptions))
        {
            Assert.Equal(HttpStatusCode.NotFound, patchSubtask.StatusCode);
        }

        using (var deleteSubtask = await userB.Client.DeleteAsync(
                   $"/api/todos/{todoA.Id}/subtasks/{subtaskA.Id}"))
        {
            Assert.Equal(HttpStatusCode.NotFound, deleteSubtask.StatusCode);
        }

        // 4. IDOR checks on User A's category and tag CRUD
        Assert.Equal(HttpStatusCode.NotFound, (await userB.Client.GetAsync(TodoApiRoutes.CategoryById(catA.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await userB.Client.PutAsJsonAsync(
            TodoApiRoutes.CategoryById(catA.Id),
            new UpdateCategoryRequest { Name = "Hacked", Color = "#000000" },
            JsonOptions)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await userB.Client.DeleteAsync(TodoApiRoutes.CategoryById(catA.Id))).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await userB.Client.GetAsync(TodoApiRoutes.TagById(tagA.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await userB.Client.PutAsJsonAsync(
            TodoApiRoutes.TagById(tagA.Id),
            new UpdateTagRequest { Name = "Hacked", Color = "#000000" },
            JsonOptions)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await userB.Client.DeleteAsync(TodoApiRoutes.TagById(tagA.Id))).StatusCode);

        // 5. Cross-owner CategoryId / TagIds assignment rejected on create & update
        using (var crossCreateCat = await userB.Client.PostAsJsonAsync(
                   TodoApiRoutes.Todos,
                   new CreateTodoRequest { Title = "Cross cat", CategoryId = catA.Id },
                   JsonOptions))
        {
            Assert.Equal(HttpStatusCode.BadRequest, crossCreateCat.StatusCode);
        }

        using (var crossCreateTag = await userB.Client.PostAsJsonAsync(
                   TodoApiRoutes.Todos,
                   new CreateTodoRequest { Title = "Cross tag", TagIds = new[] { tagA.Id } },
                   JsonOptions))
        {
            Assert.Equal(HttpStatusCode.BadRequest, crossCreateTag.StatusCode);
        }

        using (var crossUpdateCat = await userB.Client.PutAsJsonAsync(
                   TodoApiRoutes.TodoById(todoB.Id),
                   new UpdateTodoRequest { Title = "Bob personal task", IsCompleted = true, CategoryId = catA.Id },
                   JsonOptions))
        {
            Assert.Equal(HttpStatusCode.BadRequest, crossUpdateCat.StatusCode);
        }

        using (var crossUpdateTag = await userB.Client.PutAsJsonAsync(
                   TodoApiRoutes.TodoById(todoB.Id),
                   new UpdateTodoRequest { Title = "Bob personal task", IsCompleted = true, TagIds = new[] { tagA.Id } },
                   JsonOptions))
        {
            Assert.Equal(HttpStatusCode.BadRequest, crossUpdateTag.StatusCode);
        }

        // 6. Statistics are strictly scoped per owner
        var statsA = await userA.Client.GetFromJsonAsync<TodoStatisticsDto>(TodoApiRoutes.Statistics, JsonOptions);
        var statsB = await userB.Client.GetFromJsonAsync<TodoStatisticsDto>(TodoApiRoutes.Statistics, JsonOptions);

        Assert.NotNull(statsA);
        Assert.Equal(1, statsA.TotalCount);
        Assert.Equal(0, statsA.CompletedCount);
        Assert.Equal(1, statsA.ActiveCount);

        Assert.NotNull(statsB);
        Assert.Equal(1, statsB.TotalCount);
        Assert.Equal(1, statsB.CompletedCount);
        Assert.Equal(0, statsB.ActiveCount);

        // 7. User A's data remains completely untouched after all cross-owner attempts
        var verifyA = await userA.Client.GetFromJsonAsync<TodoItemDto>(TodoApiRoutes.TodoById(todoA.Id), JsonOptions);
        Assert.NotNull(verifyA);
        Assert.Equal("Alice confidential project", verifyA.Title);
        Assert.False(verifyA.IsCompleted);
        Assert.Equal(TodoStatus.InProgress, verifyA.Status);

        var verifySubtasksA = await userA.Client.GetFromJsonAsync<SubtaskListResponse>(
            $"/api/todos/{todoA.Id}/subtasks",
            JsonOptions);
        Assert.NotNull(verifySubtasksA);
        var onlySubtask = Assert.Single(verifySubtasksA.Items);
        Assert.Equal("Alice subtask", onlySubtask.Title);
        Assert.False(onlySubtask.IsCompleted);
    }

    [Fact]
    public async Task ClientSuppliedUserIdInPayload_IsIgnored_OwnerDerivedFromValidatedClaims()
    {
        using var factory = CreateFactory("claim-derived-owner.db");
        using var userA = await TestAuthHelper.CreateAuthenticatedSessionAsync(factory, "claim-a@example.com");
        using var userB = await TestAuthHelper.CreateAuthenticatedSessionAsync(factory, "claim-b@example.com");

        var spoofedPayload = JsonSerializer.Serialize(new
        {
            title = "Attempted owner spoof",
            userId = userA.UserId
        });

        using var content = new StringContent(spoofedPayload, Encoding.UTF8, "application/json");
        using var createRes = await userB.Client.PostAsync(TodoApiRoutes.Todos, content);
        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);

        var created = await createRes.Content.ReadFromJsonAsync<TodoItemDto>(JsonOptions);
        Assert.NotNull(created);

        // User B owns it; User A cannot see it
        var userAList = await userA.Client.GetFromJsonAsync<TodoListResponse>(TodoApiRoutes.Todos, JsonOptions);
        Assert.NotNull(userAList);
        Assert.Empty(userAList.Items);

        var userBList = await userB.Client.GetFromJsonAsync<TodoListResponse>(TodoApiRoutes.Todos, JsonOptions);
        Assert.NotNull(userBList);
        Assert.Single(userBList.Items, item => item.Id == created.Id);
    }

    [Fact]
    public async Task ExpiredOrInvalidCredentials_AreRejectedAcrossWorkspaceEndpoints()
    {
        using var factory = CreateFactory("invalid-creds-workspace.db");
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "invalid.jwt.token");

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(TodoApiRoutes.Todos)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(TodoApiRoutes.Statistics)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(TodoApiRoutes.Categories)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(TodoApiRoutes.Tags)).StatusCode);
    }

    private IsolationApiFactory CreateFactory(string databaseFileName)
    {
        var dbPath = Path.Combine(_tempDirectory, databaseFileName);
        return new IsolationApiFactory($"Data Source={dbPath}");
    }

    private sealed class IsolationApiFactory : WebApplicationFactory<Program>
    {
        private readonly string _connectionString;

        public IsolationApiFactory(string connectionString)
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
