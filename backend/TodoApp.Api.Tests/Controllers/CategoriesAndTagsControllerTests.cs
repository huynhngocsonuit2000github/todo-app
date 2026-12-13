using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TodoApp.Api.Contracts;
using TodoApp.Api.Controllers;
using TodoApp.Api.Entities;
using TodoApp.Api.Persistence;
using TodoApp.Api.Services;
using Xunit;

namespace TodoApp.Api.Tests.Controllers;

public sealed class CategoriesAndTagsControllerTests
{
    private static async Task<(TodoDbContext DbContext, SqliteConnection Connection)> CreateSqliteContextAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<TodoDbContext>()
            .UseSqlite(connection)
            .Options;

        var dbContext = new TodoDbContext(options);
        await dbContext.Database.MigrateAsync();

        return (dbContext, connection);
    }

    [Fact]
    public async Task CategoriesCrud_WorksAndPreservesTodosOnDelete()
    {
        var (dbContext, connection) = await CreateSqliteContextAsync();
        await using var _ = dbContext;
        await using var __ = connection;

        var controller = new CategoriesController(dbContext);

        var createResult = await controller.CreateAsync(
            new CreateCategoryRequest { Name = "Work", Color = "#3b82f6" },
            CancellationToken.None);

        var created = Assert.IsType<CreatedResult>(createResult.Result);
        var category = Assert.IsType<CategoryDto>(created.Value);
        Assert.Equal("Work", category.Name);
        Assert.Equal("#3b82f6", category.Color);

        var todo = new Todo
        {
            Title = "Finish report",
            Description = "Q4",
            IsCompleted = false,
            CreatedAt = DateTime.UtcNow,
            CategoryId = category.Id
        };
        dbContext.Todos.Add(todo);
        await dbContext.SaveChangesAsync();

        var updateResult = await controller.UpdateAsync(
            category.Id,
            new UpdateCategoryRequest { Name = "Office", Color = "#ef4444" },
            CancellationToken.None);
        var updatedOk = Assert.IsType<OkObjectResult>(updateResult.Result);
        var updatedCategory = Assert.IsType<CategoryDto>(updatedOk.Value);
        Assert.Equal("Office", updatedCategory.Name);

        var deleteResult = await controller.DeleteAsync(category.Id, CancellationToken.None);
        Assert.IsType<NoContentResult>(deleteResult);

        var persistedTodo = await dbContext.Todos.AsNoTracking().SingleAsync(t => t.Id == todo.Id);
        Assert.Null(persistedTodo.CategoryId);
    }

    [Fact]
    public async Task TagsCrud_WorksAndPreservesTodosOnDelete()
    {
        var (dbContext, connection) = await CreateSqliteContextAsync();
        await using var _ = dbContext;
        await using var __ = connection;

        var controller = new TagsController(dbContext);

        var createResult = await controller.CreateAsync(
            new CreateTagRequest { Name = "Urgent", Color = "#f59e0b" },
            CancellationToken.None);

        var created = Assert.IsType<CreatedResult>(createResult.Result);
        var tag = Assert.IsType<TagDto>(created.Value);
        Assert.Equal("Urgent", tag.Name);

        var todo = new Todo
        {
            Title = "Pay bills",
            Description = "",
            IsCompleted = false,
            CreatedAt = DateTime.UtcNow
        };
        todo.TodoTags.Add(new TodoTag { TagId = tag.Id });
        dbContext.Todos.Add(todo);
        await dbContext.SaveChangesAsync();

        var deleteResult = await controller.DeleteAsync(tag.Id, CancellationToken.None);
        Assert.IsType<NoContentResult>(deleteResult);

        var persistedTodo = await dbContext.Todos
            .AsNoTracking()
            .Include(t => t.TodoTags)
            .SingleAsync(t => t.Id == todo.Id);
        Assert.Empty(persistedTodo.TodoTags);
    }

    [Fact]
    public async Task TodoReadService_FiltersByCategoryIdAndTagId()
    {
        var (dbContext, connection) = await CreateSqliteContextAsync();
        await using var _ = dbContext;
        await using var __ = connection;

        var cat1 = new Category { Name = "Personal", Color = "#10b981" };
        var cat2 = new Category { Name = "Work", Color = "#3b82f6" };
        var tag1 = new Tag { Name = "Quick", Color = "#8b5cf6" };
        dbContext.Categories.AddRange(cat1, cat2);
        dbContext.Tags.Add(tag1);
        await dbContext.SaveChangesAsync();

        var todo1 = new Todo { Title = "Buy milk", CreatedAt = DateTime.UtcNow, CategoryId = cat1.Id };
        todo1.TodoTags.Add(new TodoTag { TagId = tag1.Id });
        var todo2 = new Todo { Title = "Write spec", CreatedAt = DateTime.UtcNow, CategoryId = cat2.Id };
        dbContext.Todos.AddRange(todo1, todo2);
        await dbContext.SaveChangesAsync();

        var readService = new TodoReadService(dbContext);

        var byCategory = await readService.GetAllAsync(new TodoQueryParameters { CategoryId = cat1.Id });
        Assert.Single(byCategory.Items);
        Assert.Equal("Buy milk", byCategory.Items[0].Title);
        Assert.Equal("Personal", byCategory.Items[0].Category?.Name);

        var byTag = await readService.GetAllAsync(new TodoQueryParameters { TagId = tag1.Id });
        Assert.Single(byTag.Items);
        Assert.Equal("Buy milk", byTag.Items[0].Title);
        Assert.Single(byTag.Items[0].Tags ?? Array.Empty<TagDto>());
    }
}
