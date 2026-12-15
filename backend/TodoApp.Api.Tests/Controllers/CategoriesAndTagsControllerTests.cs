using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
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

    private static ControllerContext CreateControllerContext(string userId) =>
        new()
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    new[] { new Claim(ClaimTypes.NameIdentifier, userId) },
                    "TestAuth"))
            }
        };

    [Fact]
    public async Task CategoriesCrud_WorksAndPreservesTodosOnDelete()
    {
        var (dbContext, connection) = await CreateSqliteContextAsync();
        await using var _ = dbContext;
        await using var __ = connection;

        var user = await TestAuthHelper.SeedUserAsync(dbContext);
        var controller = new CategoriesController(dbContext)
        {
            ControllerContext = CreateControllerContext(user.Id)
        };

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
            CategoryId = category.Id,
            UserId = user.Id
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

        var user = await TestAuthHelper.SeedUserAsync(dbContext);
        var controller = new TagsController(dbContext)
        {
            ControllerContext = CreateControllerContext(user.Id)
        };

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
            CreatedAt = DateTime.UtcNow,
            UserId = user.Id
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

        var user = await TestAuthHelper.SeedUserAsync(dbContext);
        var cat1 = new Category { Name = "Personal", Color = "#10b981", UserId = user.Id };
        var cat2 = new Category { Name = "Work", Color = "#3b82f6", UserId = user.Id };
        var tag1 = new Tag { Name = "Quick", Color = "#8b5cf6", UserId = user.Id };
        dbContext.Categories.AddRange(cat1, cat2);
        dbContext.Tags.Add(tag1);
        await dbContext.SaveChangesAsync();

        var todo1 = new Todo { Title = "Buy milk", CreatedAt = DateTime.UtcNow, CategoryId = cat1.Id, UserId = user.Id };
        todo1.TodoTags.Add(new TodoTag { TagId = tag1.Id });
        var todo2 = new Todo { Title = "Write spec", CreatedAt = DateTime.UtcNow, CategoryId = cat2.Id, UserId = user.Id };
        dbContext.Todos.AddRange(todo1, todo2);
        await dbContext.SaveChangesAsync();

        var readService = new TodoReadService(dbContext);

        var byCategory = await readService.GetAllAsync(user.Id, new TodoQueryParameters { CategoryId = cat1.Id });
        Assert.Single(byCategory.Items);
        Assert.Equal("Buy milk", byCategory.Items[0].Title);
        Assert.Equal("Personal", byCategory.Items[0].Category?.Name);

        var byTag = await readService.GetAllAsync(user.Id, new TodoQueryParameters { TagId = tag1.Id });
        Assert.Single(byTag.Items);
        Assert.Equal("Buy milk", byTag.Items[0].Title);
        Assert.Single(byTag.Items[0].Tags ?? Array.Empty<TagDto>());
    }

    [Fact]
    public async Task HttpEndpoints_CategoriesTagsAndTodoAssignments_HandleSuccessAndErrors()
    {
        var jsonOptions = TodoJsonOptions.CreateDefault();
        using var factory = new CategoriesAndTagsApiFactory();
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(factory);

        // Create category -> 201
        var catRes = await client.PostAsJsonAsync(
            TodoApiRoutes.Categories,
            new CreateCategoryRequest { Name = "Work", Color = "#3b82f6" },
            jsonOptions);
        Assert.Equal(HttpStatusCode.Created, catRes.StatusCode);
        var category = await catRes.Content.ReadFromJsonAsync<CategoryDto>(jsonOptions);
        Assert.NotNull(category);

        // Duplicate category -> 409 ApiErrorResponse
        var dupCatRes = await client.PostAsJsonAsync(
            TodoApiRoutes.Categories,
            new CreateCategoryRequest { Name = "work", Color = "#000000" },
            jsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, dupCatRes.StatusCode);
        var dupCatErr = await dupCatRes.Content.ReadFromJsonAsync<ApiErrorResponse>(jsonOptions);
        Assert.Equal(ApiErrorCodes.Conflict, dupCatErr?.ErrorCode);

        // Missing category -> 404 ApiErrorResponse
        var missingCatRes = await client.GetAsync(TodoApiRoutes.CategoryById(9999));
        Assert.Equal(HttpStatusCode.NotFound, missingCatRes.StatusCode);
        var missingCatErr = await missingCatRes.Content.ReadFromJsonAsync<ApiErrorResponse>(jsonOptions);
        Assert.Equal(ApiErrorCodes.CategoryNotFound, missingCatErr?.ErrorCode);

        // Create tag -> 201
        var tagRes = await client.PostAsJsonAsync(
            TodoApiRoutes.Tags,
            new CreateTagRequest { Name = "Urgent", Color = "#ef4444" },
            jsonOptions);
        Assert.Equal(HttpStatusCode.Created, tagRes.StatusCode);
        var tag = await tagRes.Content.ReadFromJsonAsync<TagDto>(jsonOptions);
        Assert.NotNull(tag);

        // Create todo with non-existent categoryId -> 400
        var badTodoRes = await client.PostAsJsonAsync(
            TodoApiRoutes.Todos,
            new CreateTodoRequest { Title = "Invalid cat", CategoryId = 9999 },
            jsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, badTodoRes.StatusCode);

        // Create todo with valid categoryId and tagIds -> 201
        var todoRes = await client.PostAsJsonAsync(
            TodoApiRoutes.Todos,
            new CreateTodoRequest
            {
                Title = "Assigned todo",
                CategoryId = category!.Id,
                TagIds = new[] { tag!.Id }
            },
            jsonOptions);
        Assert.Equal(HttpStatusCode.Created, todoRes.StatusCode);
        var todo = await todoRes.Content.ReadFromJsonAsync<TodoItemDto>(jsonOptions);
        Assert.NotNull(todo);
        Assert.Equal(category.Id, todo!.CategoryId);
        Assert.Single(todo.Tags ?? Array.Empty<TagDto>());

        // Update todo clearing categoryId and tagIds -> 200
        var updateTodoRes = await client.PutAsJsonAsync(
            TodoApiRoutes.TodoById(todo.Id),
            new UpdateTodoRequest
            {
                Title = "Assigned todo",
                IsCompleted = false,
                CategoryId = null,
                TagIds = Array.Empty<int>()
            },
            jsonOptions);
        Assert.Equal(HttpStatusCode.OK, updateTodoRes.StatusCode);
        var updatedTodo = await updateTodoRes.Content.ReadFromJsonAsync<TodoItemDto>(jsonOptions);
        Assert.Null(updatedTodo?.CategoryId);
        Assert.Empty(updatedTodo?.Tags ?? Array.Empty<TagDto>());
    }

    private sealed class CategoriesAndTagsApiFactory : WebApplicationFactory<Program>
    {
        private readonly SqliteConnection _connection;

        public CategoriesAndTagsApiFactory()
        {
            _connection = new SqliteConnection("Data Source=:memory:");
            _connection.Open();
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureServices(services =>
            {
                var descriptor = services.SingleOrDefault(
                    d => d.ServiceType == typeof(DbContextOptions<TodoDbContext>));
                if (descriptor is not null)
                {
                    services.Remove(descriptor);
                }

                services.AddDbContext<TodoDbContext>(options => options.UseSqlite(_connection));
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
