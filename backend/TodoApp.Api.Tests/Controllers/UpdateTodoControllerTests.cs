using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TodoApp.Api.Contracts;
using TodoApp.Api.Entities;
using TodoApp.Api.Persistence;
using Xunit;

namespace TodoApp.Api.Tests.Controllers;

/// <summary>
/// Integration tests verifying <c>PUT /api/todos/{id}</c> metadata updates,
/// completion and creation timestamp preservation, validation, and 404 responses.
/// </summary>
public sealed class UpdateTodoControllerTests : IDisposable
{
    private readonly string _databasePath;
    private readonly WebApplicationFactory<Program> _factory;
    private readonly JsonSerializerOptions _jsonOptions = TodoJsonOptions.CreateDefault();

    public UpdateTodoControllerTests()
    {
        _databasePath = Path.Combine(
            Path.GetTempPath(),
            $"todoapp-update-tests-{Guid.NewGuid():N}.db");

        _factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["ConnectionStrings:DefaultConnection"] = $"Data Source={_databasePath}"
                    });
                });
            });
    }

    [Fact]
    public async Task PutTodo_ValidPayload_UpdatesMetadataAndPreservesCompletionAndCreatedAt()
    {
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(_factory);
        var originalCreatedAt = new DateTime(2026, 12, 1, 8, 15, 30, DateTimeKind.Utc);
        var originalDeadline = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        var seededId = await SeedTodoAsync(session.UserId, new Todo
        {
            Title = "Initial title",
            Description = "Initial description",
            IsCompleted = false,
            CreatedAt = originalCreatedAt,
            Deadline = originalDeadline
        });

        var client = session.Client;
        const string payload = """
            {
              "title": "  Updated title  ",
              "description": "  Updated description  ",
              "isCompleted": true,
              "deadline": "2026-12-20T20:30:00+02:00"
            }
            """;

        using var content = new StringContent(payload, Encoding.UTF8, "application/json");
        using var response = await client.PutAsync(TodoApiRoutes.TodoById(seededId), content);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var dto = await response.Content.ReadFromJsonAsync<TodoItemDto>(_jsonOptions);
        Assert.NotNull(dto);
        Assert.Equal(seededId, dto.Id);
        Assert.Equal("Updated title", dto.Title);
        Assert.Equal("Updated description", dto.Description);
        Assert.False(dto.IsCompleted);
        Assert.Equal(originalCreatedAt, dto.CreatedAt);
        Assert.Equal(DateTimeKind.Utc, dto.CreatedAt.Kind);
        Assert.Equal(new DateTime(2026, 12, 20, 18, 30, 0, DateTimeKind.Utc), dto.Deadline);

        var persisted = await GetTodoByIdAsync(seededId);
        Assert.NotNull(persisted);
        Assert.Equal("Updated title", persisted.Title);
        Assert.Equal("Updated description", persisted.Description);
        Assert.False(persisted.IsCompleted);
        Assert.Equal(originalCreatedAt, TodoDeadlineConventions.NormalizeToUtc(persisted.CreatedAt));
        Assert.Equal(new DateTime(2026, 12, 20, 18, 30, 0, DateTimeKind.Utc), TodoDeadlineConventions.NormalizeToUtc(persisted.Deadline));
    }

    [Fact]
    public async Task PutTodo_CompletedTodo_PreservesCompletedStateAndClearsOptionalFields()
    {
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(_factory);
        var originalCreatedAt = new DateTime(2026, 11, 25, 14, 0, 0, DateTimeKind.Utc);
        var seededId = await SeedTodoAsync(session.UserId, new Todo
        {
            Title = "Completed task",
            Description = "Existing details",
            IsCompleted = true,
            CreatedAt = originalCreatedAt,
            Deadline = new DateTime(2026, 12, 5, 9, 0, 0, DateTimeKind.Utc)
        });

        var client = session.Client;
        var request = new UpdateTodoRequest
        {
            Title = "Revised completed task",
            Description = null,
            IsCompleted = false,
            Deadline = null
        };

        using var response = await client.PutAsJsonAsync(TodoApiRoutes.TodoById(seededId), request, _jsonOptions);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var dto = await response.Content.ReadFromJsonAsync<TodoItemDto>(_jsonOptions);
        Assert.NotNull(dto);
        Assert.Equal("Revised completed task", dto.Title);
        Assert.Equal(string.Empty, dto.Description);
        Assert.True(dto.IsCompleted);
        Assert.Equal(originalCreatedAt, dto.CreatedAt);
        Assert.Null(dto.Deadline);

        var persisted = await GetTodoByIdAsync(seededId);
        Assert.NotNull(persisted);
        Assert.True(persisted.IsCompleted);
        Assert.Equal(string.Empty, persisted.Description);
        Assert.Null(persisted.Deadline);
    }

    [Fact]
    public async Task PutTodo_NonExistentId_Returns404ProblemDetails()
    {
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(_factory);
        var request = new UpdateTodoRequest
        {
            Title = "Updated title",
            Description = "Updated description",
            IsCompleted = false,
            Deadline = null
        };

        using var response = await client.PutAsJsonAsync(TodoApiRoutes.TodoById(99999), request, _jsonOptions);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var error = await response.Content.ReadFromJsonAsync<ApiErrorResponse>(_jsonOptions);
        Assert.NotNull(error);
        Assert.Equal(404, error.Status);
        Assert.Equal(ApiErrorCodes.TodoNotFound, error.ErrorCode);
        Assert.Equal(ApiErrorTypes.NotFound, error.Type);
        Assert.Equal("/api/todos/99999", error.Instance);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("abc")]
    public async Task PutTodo_InvalidRouteId_Returns400ValidationError(string rawId)
    {
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(_factory);
        var request = new UpdateTodoRequest
        {
            Title = "Valid title",
            Description = "Valid description",
            IsCompleted = false
        };

        using var response = await client.PutAsJsonAsync($"{TodoApiRoutes.Todos}/{rawId}", request, _jsonOptions);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var error = await response.Content.ReadFromJsonAsync<ApiValidationErrorResponse>(_jsonOptions);
        Assert.NotNull(error);
        Assert.Equal(400, error.Status);
        Assert.Equal(ApiErrorCodes.ValidationError, error.ErrorCode);
        Assert.Equal(ApiErrorTypes.ValidationFailed, error.Type);
        Assert.True(error.Errors.ContainsKey("id"));
    }

    [Fact]
    public async Task PutTodo_BlankTitle_Returns400AndDoesNotModifyExistingTodo()
    {
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(_factory);
        var originalCreatedAt = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);
        var seededId = await SeedTodoAsync(session.UserId, new Todo
        {
            Title = "Original title",
            Description = "Original description",
            IsCompleted = false,
            CreatedAt = originalCreatedAt,
            Deadline = null
        });

        var client = session.Client;
        var request = new UpdateTodoRequest
        {
            Title = "   ",
            Description = "Should not be saved",
            IsCompleted = true
        };

        using var response = await client.PutAsJsonAsync(TodoApiRoutes.TodoById(seededId), request, _jsonOptions);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var error = await response.Content.ReadFromJsonAsync<ApiValidationErrorResponse>(_jsonOptions);
        Assert.NotNull(error);
        Assert.Equal(ApiErrorCodes.ValidationError, error.ErrorCode);
        Assert.True(error.Errors.ContainsKey("title"));

        var persisted = await GetTodoByIdAsync(seededId);
        Assert.NotNull(persisted);
        Assert.Equal("Original title", persisted.Title);
        Assert.Equal("Original description", persisted.Description);
        Assert.False(persisted.IsCompleted);
    }

    [Fact]
    public async Task PutTodo_ExceedingLengthLimits_Returns400ValidationError()
    {
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(_factory);
        var seededId = await SeedTodoAsync(session.UserId, new Todo
        {
            Title = "Valid initial title",
            Description = string.Empty,
            IsCompleted = false,
            CreatedAt = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc)
        });

        var client = session.Client;
        var request = new UpdateTodoRequest
        {
            Title = new string('t', TodoContractConstants.TitleMaxLength + 1),
            Description = new string('d', TodoContractConstants.DescriptionMaxLength + 1),
            IsCompleted = false
        };

        using var response = await client.PutAsJsonAsync(TodoApiRoutes.TodoById(seededId), request, _jsonOptions);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var error = await response.Content.ReadFromJsonAsync<ApiValidationErrorResponse>(_jsonOptions);
        Assert.NotNull(error);
        Assert.Equal(ApiErrorCodes.ValidationError, error.ErrorCode);
        Assert.True(error.Errors.ContainsKey("title"));
        Assert.True(error.Errors.ContainsKey("description"));
    }

    [Fact]
    public async Task PutTodo_MissingIsCompleted_Returns400ValidationError()
    {
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(_factory);
        var seededId = await SeedTodoAsync(session.UserId, new Todo
        {
            Title = "Existing task",
            Description = string.Empty,
            IsCompleted = false,
            CreatedAt = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc)
        });

        var client = session.Client;
        const string payload = """
            {
              "title": "Updated title",
              "description": "Updated description"
            }
            """;

        using var content = new StringContent(payload, Encoding.UTF8, "application/json");
        using var response = await client.PutAsync(TodoApiRoutes.TodoById(seededId), content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var error = await response.Content.ReadFromJsonAsync<ApiValidationErrorResponse>(_jsonOptions);
        Assert.NotNull(error);
        Assert.Equal(ApiErrorCodes.ValidationError, error.ErrorCode);
        Assert.True(error.Errors.ContainsKey("isCompleted"));
    }

    [Fact]
    public async Task PutTodo_TimezoneNaiveDeadline_Returns400ValidationError()
    {
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(_factory);
        var seededId = await SeedTodoAsync(session.UserId, new Todo
        {
            Title = "Existing task",
            Description = string.Empty,
            IsCompleted = false,
            CreatedAt = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc)
        });

        var client = session.Client;
        const string payload = """
            {
              "title": "Updated title",
              "description": "Updated description",
              "isCompleted": false,
              "deadline": "2026-12-20T18:30:00"
            }
            """;

        using var content = new StringContent(payload, Encoding.UTF8, "application/json");
        using var response = await client.PutAsync(TodoApiRoutes.TodoById(seededId), content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var error = await response.Content.ReadFromJsonAsync<ApiValidationErrorResponse>(_jsonOptions);
        Assert.NotNull(error);
        Assert.Equal(ApiErrorCodes.ValidationError, error.ErrorCode);
        Assert.True(error.Errors.ContainsKey("deadline"));
    }

    [Fact]
    public async Task PutTodo_MalformedJson_Returns400ValidationError()
    {
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(_factory);
        using var content = new StringContent("{not-valid-json", Encoding.UTF8, "application/json");
        using var response = await client.PutAsync(TodoApiRoutes.TodoById(1), content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var error = await response.Content.ReadFromJsonAsync<ApiValidationErrorResponse>(_jsonOptions);
        Assert.NotNull(error);
        Assert.Equal(ApiErrorCodes.ValidationError, error.ErrorCode);
        Assert.NotEmpty(error.Errors);
    }

    [Fact]
    public async Task PutTodo_NonJsonContentType_Returns415UnsupportedMediaType()
    {
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(_factory);
        using var content = new StringContent("plain text", Encoding.UTF8, "text/plain");
        using var response = await client.PutAsync(TodoApiRoutes.TodoById(1), content);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var error = await response.Content.ReadFromJsonAsync<ApiErrorResponse>(_jsonOptions);
        Assert.NotNull(error);
        Assert.Equal(415, error.Status);
        Assert.Equal(ApiErrorCodes.UnsupportedMediaType, error.ErrorCode);
    }

    [Fact]
    public async Task PutTodo_UpdatesPriorityWhenProvided_AndPreservesWhenOmitted()
    {
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(_factory);
        var seededId = await SeedTodoAsync(session.UserId, new Todo
        {
            Title = "Prioritized task",
            Description = "Initial details",
            IsCompleted = false,
            CreatedAt = new DateTime(2026, 12, 3, 10, 0, 0, DateTimeKind.Utc),
            Priority = TodoPriority.Low
        });

        var client = session.Client;

        var updateToHigh = new UpdateTodoRequest
        {
            Title = "Prioritized task",
            Description = "Escalated",
            IsCompleted = false,
            Deadline = null,
            Priority = TodoPriority.High
        };

        using var highResponse = await client.PutAsJsonAsync(TodoApiRoutes.TodoById(seededId), updateToHigh, _jsonOptions);
        Assert.Equal(HttpStatusCode.OK, highResponse.StatusCode);

        var highDto = await highResponse.Content.ReadFromJsonAsync<TodoItemDto>(_jsonOptions);
        Assert.NotNull(highDto);
        Assert.Equal(TodoPriority.High, highDto.Priority);

        const string omitPriorityPayload = """
            {
              "title": "Prioritized task edited",
              "description": "Priority omitted",
              "isCompleted": false,
              "deadline": null
            }
            """;

        using var content = new StringContent(omitPriorityPayload, Encoding.UTF8, "application/json");
        using var preserveResponse = await client.PutAsync(TodoApiRoutes.TodoById(seededId), content);
        Assert.Equal(HttpStatusCode.OK, preserveResponse.StatusCode);

        var preserveDto = await preserveResponse.Content.ReadFromJsonAsync<TodoItemDto>(_jsonOptions);
        Assert.NotNull(preserveDto);
        Assert.Equal(TodoPriority.High, preserveDto.Priority);

        var persisted = await GetTodoByIdAsync(seededId);
        Assert.NotNull(persisted);
        Assert.Equal(TodoPriority.High, persisted.Priority);
    }

    [Theory]
    [InlineData("""{"title":"Valid","isCompleted":false,"priority":"urgent"}""")]
    [InlineData("""{"title":"Valid","isCompleted":false,"priority":2}""")]
    public async Task PutTodo_InvalidPriority_Returns400ValidationError(string payload)
    {
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(_factory);
        var seededId = await SeedTodoAsync(session.UserId, new Todo
        {
            Title = "Original task",
            Description = string.Empty,
            IsCompleted = false,
            CreatedAt = new DateTime(2026, 12, 3, 10, 0, 0, DateTimeKind.Utc),
            Priority = TodoPriority.Medium
        });

        var client = session.Client;
        using var content = new StringContent(payload, Encoding.UTF8, "application/json");
        using var response = await client.PutAsync(TodoApiRoutes.TodoById(seededId), content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var error = await response.Content.ReadFromJsonAsync<ApiValidationErrorResponse>(_jsonOptions);
        Assert.NotNull(error);
        Assert.Equal(ApiErrorCodes.ValidationError, error.ErrorCode);
        Assert.True(error.Errors.ContainsKey("priority"));

        var persisted = await GetTodoByIdAsync(seededId);
        Assert.NotNull(persisted);
        Assert.Equal(TodoPriority.Medium, persisted.Priority);
    }

    private async Task<int> SeedTodoAsync(string userId, Todo todo)
    {
        todo.UserId = userId;
        using var scope = _factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<TodoDbContext>();
        dbContext.Todos.Add(todo);
        await dbContext.SaveChangesAsync();
        return todo.Id;
    }

    private async Task<Todo?> GetTodoByIdAsync(int id)
    {
        using var scope = _factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<TodoDbContext>();
        return await dbContext.Todos.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
    }

    public void Dispose()
    {
        _factory.Dispose();
        SqliteConnection.ClearAllPools();

        try
        {
            if (File.Exists(_databasePath))
            {
                File.Delete(_databasePath);
            }
        }
        catch (IOException)
        {
        }
    }
}
