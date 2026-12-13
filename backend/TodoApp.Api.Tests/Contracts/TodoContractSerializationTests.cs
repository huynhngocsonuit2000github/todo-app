using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TodoApp.Api.Contracts;
using Xunit;
using MvcJsonOptions = Microsoft.AspNetCore.Mvc.JsonOptions;

namespace TodoApp.Api.Tests.Contracts;

/// <summary>
/// Serialization and JSON wire-format tests for TodoApp shared REST contracts.
/// </summary>
public sealed class TodoContractSerializationTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;
    private readonly JsonSerializerOptions _jsonOptions = TodoJsonOptions.CreateDefault();

    public TodoContractSerializationTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }

    [Fact]
    public void TodoItemDto_SerializesCamelCaseAndUtcTimestamps()
    {
        var createdAt = new DateTime(2026, 12, 13, 7, 15, 30, DateTimeKind.Utc);
        var deadline = new DateTime(2026, 12, 20, 18, 0, 0, DateTimeKind.Utc);
        var dto = new TodoItemDto(
            Id: 42,
            Title: "Define Todo API contracts",
            Description: "Document DTOs and error responses.",
            IsCompleted: false,
            CreatedAt: createdAt,
            Deadline: deadline,
            Priority: TodoPriority.High);

        var json = JsonSerializer.Serialize(dto, _jsonOptions);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        Assert.Equal(42, root.GetProperty("id").GetInt32());
        Assert.Equal("Define Todo API contracts", root.GetProperty("title").GetString());
        Assert.Equal("Document DTOs and error responses.", root.GetProperty("description").GetString());
        Assert.False(root.GetProperty("isCompleted").GetBoolean());
        Assert.Equal("high", root.GetProperty("priority").GetString());
        Assert.EndsWith("Z", root.GetProperty("createdAt").GetString());
        Assert.EndsWith("Z", root.GetProperty("deadline").GetString());

        var roundTripped = JsonSerializer.Deserialize<TodoItemDto>(json, _jsonOptions);
        Assert.NotNull(roundTripped);
        Assert.Equal(dto, roundTripped);
        Assert.Equal(DateTimeKind.Utc, roundTripped.CreatedAt.Kind);
        Assert.Equal(DateTimeKind.Utc, roundTripped.Deadline!.Value.Kind);
    }

    [Fact]
    public void TodoItemDto_WithNullDeadline_SerializesDeadlineAsNull()
    {
        var dto = new TodoItemDto(
            Id: 1,
            Title: "No deadline task",
            Description: string.Empty,
            IsCompleted: true,
            CreatedAt: new DateTime(2026, 12, 13, 7, 0, 0, DateTimeKind.Utc),
            Deadline: null);

        var json = JsonSerializer.Serialize(dto, _jsonOptions);
        using var document = JsonDocument.Parse(json);

        Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("deadline").ValueKind);

        var roundTripped = JsonSerializer.Deserialize<TodoItemDto>(json, _jsonOptions);
        Assert.NotNull(roundTripped);
        Assert.Null(roundTripped.Deadline);
    }

    [Fact]
    public void TodoItemDto_WithUnspecifiedDateTimeKind_SerializesWithUtcSuffix()
    {
        var unspecifiedCreatedAt = new DateTime(2026, 12, 13, 7, 0, 0, DateTimeKind.Unspecified);
        var unspecifiedDeadline = new DateTime(2026, 12, 15, 12, 30, 0, DateTimeKind.Unspecified);
        var dto = new TodoItemDto(
            Id: 2,
            Title: "SQLite timestamp normalization",
            Description: string.Empty,
            IsCompleted: false,
            CreatedAt: unspecifiedCreatedAt,
            Deadline: unspecifiedDeadline);

        var json = JsonSerializer.Serialize(dto, _jsonOptions);
        using var document = JsonDocument.Parse(json);

        Assert.EndsWith("Z", document.RootElement.GetProperty("createdAt").GetString());
        Assert.EndsWith("Z", document.RootElement.GetProperty("deadline").GetString());
    }

    [Fact]
    public void CreateTodoRequest_DeserializesOffsetDeadline_ToUtc()
    {
        const string json = """
            {
              "title": "Submit report",
              "description": "Quarterly summary",
              "deadline": "2026-12-20T20:30:00+02:00"
            }
            """;

        var request = JsonSerializer.Deserialize<CreateTodoRequest>(json, _jsonOptions);

        Assert.NotNull(request);
        Assert.Equal("Submit report", request.Title);
        Assert.Equal("Quarterly summary", request.Description);
        Assert.NotNull(request.Deadline);
        Assert.Equal(DateTimeKind.Utc, request.Deadline.Value.Kind);
        Assert.Equal(new DateTime(2026, 12, 20, 18, 30, 0, DateTimeKind.Utc), request.Deadline.Value);
    }

    [Theory]
    [InlineData("2026-12-20T18:30:00")]
    [InlineData("2026-12-20")]
    [InlineData("")]
    [InlineData("not-a-date")]
    public void CreateTodoRequest_RejectsTimezoneNaiveOrInvalidDeadline(string invalidDeadline)
    {
        var json = JsonSerializer.Serialize(new
        {
            title = "Invalid deadline task",
            deadline = invalidDeadline
        });

        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<CreateTodoRequest>(json, _jsonOptions));
    }

    [Fact]
    public void UpdateTodoRequest_AndCompletionRequest_RoundTrip()
    {
        var updateRequest = new UpdateTodoRequest
        {
            Title = "Updated title",
            Description = "Updated description",
            IsCompleted = true,
            Deadline = null
        };

        var updateJson = JsonSerializer.Serialize(updateRequest, _jsonOptions);
        var updateRoundTrip = JsonSerializer.Deserialize<UpdateTodoRequest>(updateJson, _jsonOptions);
        Assert.Equal(updateRequest, updateRoundTrip);

        var completionRequest = new UpdateTodoCompletionRequest { IsCompleted = false };
        var completionJson = JsonSerializer.Serialize(completionRequest, _jsonOptions);
        var completionRoundTrip = JsonSerializer.Deserialize<UpdateTodoCompletionRequest>(completionJson, _jsonOptions);
        Assert.Equal(completionRequest, completionRoundTrip);
    }

    [Fact]
    public void TodoListResponse_AndTodoStatisticsDto_SerializeCamelCase()
    {
        var listResponse = new TodoListResponse(
            Items: new[]
            {
                new TodoItemDto(
                    1,
                    "Task 1",
                    string.Empty,
                    false,
                    new DateTime(2026, 12, 13, 7, 0, 0, DateTimeKind.Utc),
                    null)
            },
            TotalCount: 1);

        var listJson = JsonSerializer.Serialize(listResponse, _jsonOptions);
        using (var listDoc = JsonDocument.Parse(listJson))
        {
            Assert.Equal(1, listDoc.RootElement.GetProperty("totalCount").GetInt32());
            Assert.Equal(1, listDoc.RootElement.GetProperty("items").GetArrayLength());
        }

        var stats = new TodoStatisticsDto(
            TotalCount: 10,
            CompletedCount: 4,
            ActiveCount: 6,
            OverdueCount: 2,
            DueTodayCount: 1,
            UpcomingCount: 2,
            NoDeadlineCount: 3,
            CompletionRate: 40.0,
            ComputedAtUtc: new DateTime(2026, 12, 13, 7, 0, 0, DateTimeKind.Utc));

        var statsJson = JsonSerializer.Serialize(stats, _jsonOptions);
        using (var statsDoc = JsonDocument.Parse(statsJson))
        {
            var root = statsDoc.RootElement;
            Assert.Equal(10, root.GetProperty("totalCount").GetInt32());
            Assert.Equal(4, root.GetProperty("completedCount").GetInt32());
            Assert.Equal(6, root.GetProperty("activeCount").GetInt32());
            Assert.Equal(2, root.GetProperty("overdueCount").GetInt32());
            Assert.Equal(1, root.GetProperty("dueTodayCount").GetInt32());
            Assert.Equal(2, root.GetProperty("upcomingCount").GetInt32());
            Assert.Equal(3, root.GetProperty("noDeadlineCount").GetInt32());
            Assert.Equal(40.0, root.GetProperty("completionRate").GetDouble());
            Assert.EndsWith("Z", root.GetProperty("computedAtUtc").GetString());
        }
    }

    [Fact]
    public void ContractEnums_SerializeAsCamelCaseStrings_AndRejectNumericValues()
    {
        Assert.Equal("\"active\"", JsonSerializer.Serialize(TodoCompletionFilter.Active, _jsonOptions));
        Assert.Equal("\"low\"", JsonSerializer.Serialize(TodoPriority.Low, _jsonOptions));
        Assert.Equal("\"medium\"", JsonSerializer.Serialize(TodoPriority.Medium, _jsonOptions));
        Assert.Equal("\"high\"", JsonSerializer.Serialize(TodoPriority.High, _jsonOptions));
        Assert.Equal("\"all\"", JsonSerializer.Serialize(TodoPriorityFilter.All, _jsonOptions));
        Assert.Equal("\"high\"", JsonSerializer.Serialize(TodoPriorityFilter.High, _jsonOptions));
        Assert.Equal("\"dueToday\"", JsonSerializer.Serialize(TodoDeadlineFilter.DueToday, _jsonOptions));
        Assert.Equal("\"hasDeadline\"", JsonSerializer.Serialize(TodoDeadlineFilter.HasDeadline, _jsonOptions));
        Assert.Equal("\"overdue\"", JsonSerializer.Serialize(TodoDeadlineStatus.Overdue, _jsonOptions));
        Assert.Equal("\"createdAt\"", JsonSerializer.Serialize(TodoSortField.CreatedAt, _jsonOptions));
        Assert.Equal("\"isCompleted\"", JsonSerializer.Serialize(TodoSortField.IsCompleted, _jsonOptions));
        Assert.Equal("\"priority\"", JsonSerializer.Serialize(TodoSortField.Priority, _jsonOptions));
        Assert.Equal("\"desc\"", JsonSerializer.Serialize(SortDirection.Desc, _jsonOptions));

        Assert.Equal(
            TodoDeadlineFilter.DueToday,
            JsonSerializer.Deserialize<TodoDeadlineFilter>("\"dueToday\"", _jsonOptions));
        Assert.Equal(
            TodoPriority.High,
            JsonSerializer.Deserialize<TodoPriority>("\"high\"", _jsonOptions));

        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<TodoCompletionFilter>("1", _jsonOptions));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<TodoPriority>("1", _jsonOptions));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<TodoPriority>("\"urgent\"", _jsonOptions));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<TodoPriorityFilter>("2", _jsonOptions));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<TodoDeadlineFilter>("2", _jsonOptions));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<TodoSortField>("0", _jsonOptions));
    }

    [Fact]
    public void HostMvcJsonOptions_UseTodoContractSerializationSettings()
    {
        using var factory = _factory.WithWebHostBuilder(builder =>
            builder.UseSetting("Persistence:AutoMigrate", "false"));
        using var scope = factory.Services.CreateScope();
        var mvcJsonOptions = scope.ServiceProvider.GetRequiredService<IOptions<MvcJsonOptions>>().Value;
        var serializerOptions = mvcJsonOptions.JsonSerializerOptions;

        Assert.Equal(JsonNamingPolicy.CamelCase, serializerOptions.PropertyNamingPolicy);
        Assert.Equal(JsonNamingPolicy.CamelCase, serializerOptions.DictionaryKeyPolicy);
        Assert.Contains(serializerOptions.Converters, converter => converter is JsonStringEnumConverter);
        Assert.Contains(serializerOptions.Converters, converter => converter is UtcDateTimeJsonConverter);
    }
}
