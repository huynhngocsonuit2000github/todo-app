using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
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
        var todo = new Todo
        {
            Title = "Parent Todo",
            Description = "Has subtasks",
            IsCompleted = false,
            CreatedAt = DateTime.UtcNow
        };
        _dbContext.Todos.Add(todo);
        await _dbContext.SaveChangesAsync();

        var first = await _service.CreateAsync(todo.Id, new CreateSubtaskRequest { Title = "First" }, CancellationToken.None);
        var second = await _service.CreateAsync(todo.Id, new CreateSubtaskRequest { Title = "Second" }, CancellationToken.None);

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.False(first!.IsCompleted);

        var (_, completedFirst) = await _service.UpdateCompletionAsync(todo.Id, first.Id, true, CancellationToken.None);
        Assert.NotNull(completedFirst);
        Assert.True(completedFirst!.IsCompleted);

        var list = await _service.GetByTodoIdAsync(todo.Id, CancellationToken.None);
        Assert.NotNull(list);
        Assert.Equal(2, list!.TotalCount);
        Assert.Equal(1, list.CompletedCount);
        Assert.Equal(50, list.CompletionPercentage);

        var (_, updatedSecond) = await _service.UpdateAsync(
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

        var (todoExists, deleted) = await _service.DeleteAsync(todo.Id, first.Id, CancellationToken.None);
        Assert.True(todoExists);
        Assert.True(deleted);

        var listAfterDelete = await _service.GetByTodoIdAsync(todo.Id, CancellationToken.None);
        Assert.Equal(1, listAfterDelete!.TotalCount);
        Assert.Equal(100, listAfterDelete.CompletionPercentage);
    }

    [Fact]
    public async Task DeletingTodo_CascadesToSubtasks()
    {
        var todo = new Todo
        {
            Title = "Cascade Parent",
            Description = string.Empty,
            IsCompleted = false,
            CreatedAt = DateTime.UtcNow
        };
        _dbContext.Todos.Add(todo);
        await _dbContext.SaveChangesAsync();

        await _service.CreateAsync(todo.Id, new CreateSubtaskRequest { Title = "Child 1" }, CancellationToken.None);
        await _service.CreateAsync(todo.Id, new CreateSubtaskRequest { Title = "Child 2" }, CancellationToken.None);

        _dbContext.Todos.Remove(todo);
        await _dbContext.SaveChangesAsync();

        var remainingSubtasks = await _dbContext.Subtasks.CountAsync(s => s.TodoId == todo.Id);
        Assert.Equal(0, remainingSubtasks);
    }
}
