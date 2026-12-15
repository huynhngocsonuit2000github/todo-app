using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using TodoApp.Api.Contracts;
using TodoApp.Api.Entities;
using TodoApp.Api.Persistence;
using TodoApp.Api.Services;
using Xunit;

namespace TodoApp.Api.Tests;

public sealed class SubtaskEndpointsTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly TodoDbContext _dbContext;
    private readonly SubtaskService _service;

    public SubtaskEndpointsTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<TodoDbContext>()
            .UseSqlite(_connection)
            .Options;

        _dbContext = new TodoDbContext(options);
        _dbContext.Database.Migrate();
        _service = new SubtaskService(_dbContext);
    }

    public void Dispose()
    {
        _dbContext.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task CrudAndProgressCalculation_WorkAsExpected()
    {
        var user = await TestAuthHelper.SeedUserAsync(_dbContext);
        var todo = new Todo
        {
            Title = "Parent Todo",
            Description = "Has subtasks",
            IsCompleted = false,
            CreatedAt = DateTime.UtcNow,
            UserId = user.Id
        };
        _dbContext.Todos.Add(todo);
        await _dbContext.SaveChangesAsync();

        var first = await _service.CreateAsync(user.Id, todo.Id, new CreateSubtaskRequest { Title = "First" }, CancellationToken.None);
        var second = await _service.CreateAsync(user.Id, todo.Id, new CreateSubtaskRequest { Title = "Second" }, CancellationToken.None);

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.False(first!.IsCompleted);

        var (_, completedFirst) = await _service.UpdateCompletionAsync(user.Id, todo.Id, first.Id, true, CancellationToken.None);
        Assert.NotNull(completedFirst);
        Assert.True(completedFirst!.IsCompleted);

        var list = await _service.GetByTodoIdAsync(user.Id, todo.Id, CancellationToken.None);
        Assert.NotNull(list);
        Assert.Equal(2, list!.TotalCount);
        Assert.Equal(1, list.CompletedCount);
        Assert.Equal(50, list.CompletionPercentage);

        var (_, updatedSecond) = await _service.UpdateAsync(
            user.Id,
            todo.Id,
            second!.Id,
            new UpdateSubtaskRequest { Title = "Second Updated", IsCompleted = true },
            CancellationToken.None);
        Assert.NotNull(updatedSecond);
        Assert.Equal("Second Updated", updatedSecond!.Title);
        Assert.True(updatedSecond.IsCompleted);

        var parentAfterAllComplete = await _dbContext.Todos.FindAsync(todo.Id);
        Assert.NotNull(parentAfterAllComplete);
        Assert.False(parentAfterAllComplete!.IsCompleted);

        var (todoExists, deleted) = await _service.DeleteAsync(user.Id, todo.Id, first.Id, CancellationToken.None);
        Assert.True(todoExists);
        Assert.True(deleted);

        var listAfterDelete = await _service.GetByTodoIdAsync(user.Id, todo.Id, CancellationToken.None);
        Assert.Equal(1, listAfterDelete!.TotalCount);
        Assert.Equal(100, listAfterDelete.CompletionPercentage);
    }

    [Fact]
    public async Task DeletingTodo_CascadesToSubtasks()
    {
        var user = await TestAuthHelper.SeedUserAsync(_dbContext);
        var todo = new Todo
        {
            Title = "Cascade Parent",
            Description = string.Empty,
            IsCompleted = false,
            CreatedAt = DateTime.UtcNow,
            UserId = user.Id
        };
        _dbContext.Todos.Add(todo);
        await _dbContext.SaveChangesAsync();

        await _service.CreateAsync(user.Id, todo.Id, new CreateSubtaskRequest { Title = "Child 1" }, CancellationToken.None);
        await _service.CreateAsync(user.Id, todo.Id, new CreateSubtaskRequest { Title = "Child 2" }, CancellationToken.None);

        _dbContext.Todos.Remove(todo);
        await _dbContext.SaveChangesAsync();

        var remainingSubtasks = await _dbContext.Subtasks.CountAsync(s => s.TodoId == todo.Id);
        Assert.Equal(0, remainingSubtasks);
    }
}

public sealed class SubtaskControllerIntegrationTests : IAsyncLifetime
{
    private readonly SubtaskApiFactory _factory = new();
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        _client = await TestAuthHelper.CreateAuthenticatedClientAsync(_factory);
    }

    public Task DisposeAsync()
    {
        _client.Dispose();
        _factory.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task SubtaskEndpoints_EnforceContractsValidationAndIsolation()
    {
        var createTodoResponse = await _client.PostAsJsonAsync("/api/todos", new { title = "Parent Todo" });
        Assert.Equal(HttpStatusCode.Created, createTodoResponse.StatusCode);
        var todo = await createTodoResponse.Content.ReadFromJsonAsync<TodoItemDto>(TodoJsonOptions.CreateDefault());
        Assert.NotNull(todo);

        // Blank title returns 400 with VALIDATION_ERROR
        var invalidCreate = await _client.PostAsJsonAsync($"/api/todos/{todo.Id}/subtasks", new { title = "   " });
        Assert.Equal(HttpStatusCode.BadRequest, invalidCreate.StatusCode);
        var validationError = await invalidCreate.Content.ReadFromJsonAsync<ApiValidationErrorResponse>(TodoJsonOptions.CreateDefault());
        Assert.NotNull(validationError);
        Assert.Equal(ApiErrorCodes.ValidationError, validationError.ErrorCode);

        // Unsupported media type returns 415 with UNSUPPORTED_MEDIA_TYPE
        using var textContent = new StringContent("{\"title\":\"x\"}", Encoding.UTF8, "text/plain");
        var unsupported = await _client.PostAsync($"/api/todos/{todo.Id}/subtasks", textContent);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, unsupported.StatusCode);

        // Create subtask returns 201
        var createSubtask = await _client.PostAsJsonAsync($"/api/todos/{todo.Id}/subtasks", new { title = "Subtask 1" });
        Assert.Equal(HttpStatusCode.Created, createSubtask.StatusCode);
        var created = await createSubtask.Content.ReadFromJsonAsync<SubtaskItemDto>(TodoJsonOptions.CreateDefault());
        Assert.NotNull(created);

        // Missing subtask on existing todo returns 404 SUBTASK_NOT_FOUND
        var missingSubtask = await _client.PatchAsJsonAsync(
            $"/api/todos/{todo.Id}/subtasks/99999/completion",
            new { isCompleted = true });
        Assert.Equal(HttpStatusCode.NotFound, missingSubtask.StatusCode);
        var notFoundError = await missingSubtask.Content.ReadFromJsonAsync<ApiErrorResponse>(TodoJsonOptions.CreateDefault());
        Assert.NotNull(notFoundError);
        Assert.Equal(ApiErrorCodes.SubtaskNotFound, notFoundError.ErrorCode);

        // Delete subtask returns 204
        var deleteSubtask = await _client.DeleteAsync($"/api/todos/{todo.Id}/subtasks/{created.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleteSubtask.StatusCode);
    }

    private sealed class SubtaskApiFactory : WebApplicationFactory<Program>
    {
        private readonly string _databasePath = Path.Combine(
            Path.GetTempPath(),
            $"todoapp-subtask-tests-{Guid.NewGuid():N}.db");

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

            if (disposing)
            {
                SqliteConnection.ClearAllPools();
                TryDeleteFile(_databasePath);
                TryDeleteFile($"{_databasePath}-shm");
                TryDeleteFile($"{_databasePath}-wal");
            }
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
