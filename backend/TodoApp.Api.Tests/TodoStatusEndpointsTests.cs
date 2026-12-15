using System.Net;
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
using Xunit;

namespace TodoApp.Api.Tests;

/// <summary>
/// Integration and backward-compatibility tests for <c>PATCH /api/todos/{id}/status</c>
/// and workflow status synchronization with completion and statistics.
/// </summary>
public sealed class TodoStatusEndpointsTests
{
    private static readonly JsonSerializerOptions JsonOptions = TodoJsonOptions.CreateDefault();

    [Fact]
    public async Task PatchStatus_TransitionsBetweenColumnsAndSynchronizesIsCompleted()
    {
        using var factory = new TodoStatusApiFactory();
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(factory);
        var seeded = await SeedTodoAsync(factory, session.UserId, new Todo
        {
            Title = "Kanban workflow task",
            Description = "Verify bidirectional status transitions.",
            IsCompleted = false,
            Status = TodoStatus.Todo,
            CreatedAt = new DateTime(2026, 12, 13, 8, 30, 0, DateTimeKind.Utc),
            Priority = TodoPriority.High
        });

        var client = session.Client;

        // Todo -> InProgress
        using (var response = await SendPatchJsonAsync(client, TodoApiRoutes.TodoStatus(seeded.Id), """{"status":"inProgress"}"""))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var dto = JsonSerializer.Deserialize<TodoItemDto>(await response.Content.ReadAsStringAsync(), JsonOptions);
            Assert.NotNull(dto);
            Assert.Equal(TodoStatus.InProgress, dto.Status);
            Assert.False(dto.IsCompleted);
        }

        // InProgress -> Done
        using (var response = await SendPatchJsonAsync(client, TodoApiRoutes.TodoStatus(seeded.Id), """{"status":"done"}"""))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var dto = JsonSerializer.Deserialize<TodoItemDto>(await response.Content.ReadAsStringAsync(), JsonOptions);
            Assert.NotNull(dto);
            Assert.Equal(TodoStatus.Done, dto.Status);
            Assert.True(dto.IsCompleted);
        }

        // Done -> Todo (backward transition)
        using (var response = await SendPatchJsonAsync(client, TodoApiRoutes.TodoStatus(seeded.Id), """{"status":"todo"}"""))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var dto = JsonSerializer.Deserialize<TodoItemDto>(await response.Content.ReadAsStringAsync(), JsonOptions);
            Assert.NotNull(dto);
            Assert.Equal(TodoStatus.Todo, dto.Status);
            Assert.False(dto.IsCompleted);
        }
    }

    [Fact]
    public async Task PatchCompletion_MaintainsCompatibilityWithTodoStatus()
    {
        using var factory = new TodoStatusApiFactory();
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(factory);
        var seeded = await SeedTodoAsync(factory, session.UserId, new Todo
        {
            Title = "Completion compatibility",
            IsCompleted = false,
            Status = TodoStatus.InProgress,
            CreatedAt = new DateTime(2026, 12, 13, 9, 0, 0, DateTimeKind.Utc),
            Priority = TodoPriority.Medium
        });

        var client = session.Client;

        using (var completeResponse = await SendPatchJsonAsync(client, TodoApiRoutes.TodoCompletion(seeded.Id), """{"isCompleted":true}"""))
        {
            Assert.Equal(HttpStatusCode.OK, completeResponse.StatusCode);
            var dto = JsonSerializer.Deserialize<TodoItemDto>(await completeResponse.Content.ReadAsStringAsync(), JsonOptions);
            Assert.NotNull(dto);
            Assert.True(dto.IsCompleted);
            Assert.Equal(TodoStatus.Done, dto.Status);
        }

        using (var reopenResponse = await SendPatchJsonAsync(client, TodoApiRoutes.TodoCompletion(seeded.Id), """{"isCompleted":false}"""))
        {
            Assert.Equal(HttpStatusCode.OK, reopenResponse.StatusCode);
            var dto = JsonSerializer.Deserialize<TodoItemDto>(await reopenResponse.Content.ReadAsStringAsync(), JsonOptions);
            Assert.NotNull(dto);
            Assert.False(dto.IsCompleted);
            Assert.Equal(TodoStatus.Todo, dto.Status);
        }
    }

    [Fact]
    public async Task PatchStatus_UpdatesStatisticsConsistently()
    {
        using var factory = new TodoStatusApiFactory();
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(factory);
        var seeded = await SeedTodoAsync(factory, session.UserId, new Todo
        {
            Title = "Stats sync task",
            IsCompleted = false,
            Status = TodoStatus.Todo,
            CreatedAt = new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc)
        });

        var client = session.Client;

        using var patchResponse = await SendPatchJsonAsync(client, TodoApiRoutes.TodoStatus(seeded.Id), """{"status":"done"}""");
        Assert.Equal(HttpStatusCode.OK, patchResponse.StatusCode);

        using var statsResponse = await client.GetAsync(TodoApiRoutes.Statistics);
        Assert.Equal(HttpStatusCode.OK, statsResponse.StatusCode);
        var stats = JsonSerializer.Deserialize<TodoStatisticsDto>(await statsResponse.Content.ReadAsStringAsync(), JsonOptions);
        Assert.NotNull(stats);
        Assert.Equal(1, stats.TotalCount);
        Assert.Equal(1, stats.CompletedCount);
        Assert.Equal(0, stats.ActiveCount);
    }

    [Fact]
    public async Task PatchStatus_WithInvalidOrMissingStatus_ReturnsBadRequest()
    {
        using var factory = new TodoStatusApiFactory();
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(factory);
        var seeded = await SeedTodoAsync(factory, session.UserId, new Todo
        {
            Title = "Invalid status test",
            IsCompleted = false,
            Status = TodoStatus.Todo,
            CreatedAt = new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc)
        });

        var client = session.Client;

        using var invalidResponse = await SendPatchJsonAsync(client, TodoApiRoutes.TodoStatus(seeded.Id), """{"status":"archived"}""");
        Assert.Equal(HttpStatusCode.BadRequest, invalidResponse.StatusCode);

        using var missingResponse = await SendPatchJsonAsync(client, TodoApiRoutes.TodoStatus(seeded.Id), """{}""");
        Assert.Equal(HttpStatusCode.BadRequest, missingResponse.StatusCode);
    }

    [Fact]
    public async Task PatchStatus_WithNonPositiveId_ReturnsBadRequest()
    {
        using var factory = new TodoStatusApiFactory();
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(factory);

        using var response = await SendPatchJsonAsync(client, TodoApiRoutes.TodoStatus(0), """{"status":"done"}""");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PatchStatus_WithUnsupportedMediaType_Returns415()
    {
        using var factory = new TodoStatusApiFactory();
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(factory);

        using var request = new HttpRequestMessage(HttpMethod.Patch, TodoApiRoutes.TodoStatus(1))
        {
            Content = new StringContent("""{"status":"done"}""", Encoding.UTF8, "text/plain")
        };

        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
    }

    [Fact]
    public async Task PatchStatus_WhenTodoDoesNotExist_Returns404()
    {
        using var factory = new TodoStatusApiFactory();
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(factory);

        using var response = await SendPatchJsonAsync(client, TodoApiRoutes.TodoStatus(9999), """{"status":"done"}""");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static async Task<Todo> SeedTodoAsync(TodoStatusApiFactory factory, string userId, Todo todo)
    {
        todo.UserId = userId;
        using var scope = factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<TodoDbContext>();
        dbContext.Todos.Add(todo);
        await dbContext.SaveChangesAsync();
        return todo;
    }

    private static Task<HttpResponseMessage> SendPatchJsonAsync(HttpClient client, string route, string json)
    {
        var content = new StringContent(json, Encoding.UTF8, "application/json");
        return client.PatchAsync(route, content);
    }

    private sealed class TodoStatusApiFactory : WebApplicationFactory<Program>, IDisposable
    {
        private readonly SqliteConnection _connection;

        public TodoStatusApiFactory()
        {
            _connection = new SqliteConnection("Data Source=:memory:");
            _connection.Open();
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Persistence:UseInMemoryDatabase"] = "false",
                    ["Persistence:AutoMigrate"] = "false",
                    ["Persistence:ConnectionString"] = _connection.ConnectionString
                });
            });

            builder.ConfigureServices(services =>
            {
                var descriptor = services.SingleOrDefault(
                    d => d.ServiceType == typeof(DbContextOptions<TodoDbContext>));
                if (descriptor is not null)
                {
                    services.Remove(descriptor);
                }

                services.AddDbContext<TodoDbContext>(options => options.UseSqlite(_connection));

                using var sp = services.BuildServiceProvider();
                using var scope = sp.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<TodoDbContext>();
                db.Database.EnsureCreated();
            });
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                _connection.Dispose();
            }
        }
    }
}
