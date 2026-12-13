using System.Text.Json;
using Microsoft.AspNetCore.Http;
using TodoApp.Api.Contracts;
using Xunit;

namespace TodoApp.Api.Tests.Contracts;

/// <summary>
/// Contract tests verifying RFC 7807 ProblemDetails and ValidationProblemDetails error responses.
/// </summary>
public sealed class TodoErrorContractTests
{
    private readonly JsonSerializerOptions _jsonOptions = TodoJsonOptions.CreateDefault();

    [Fact]
    public void ApiErrorResponse_Factories_PopulateExpectedFields()
    {
        var notFound = ApiErrorResponse.TodoNotFound(42, traceId: "trace-1");
        Assert.Equal(ApiErrorTypes.NotFound, notFound.Type);
        Assert.Equal(StatusCodes.Status404NotFound, notFound.Status);
        Assert.Equal(ApiErrorCodes.TodoNotFound, notFound.ErrorCode);
        Assert.Equal("/api/todos/42", notFound.Instance);
        Assert.Contains("42", notFound.Detail);
        Assert.Equal("trace-1", notFound.TraceId);

        var invalid = ApiErrorResponse.InvalidRequest("Route id must be positive.", "/api/todos/0");
        Assert.Equal(ApiErrorTypes.InvalidRequest, invalid.Type);
        Assert.Equal(StatusCodes.Status400BadRequest, invalid.Status);
        Assert.Equal(ApiErrorCodes.InvalidRequest, invalid.ErrorCode);

        var unsupported = ApiErrorResponse.UnsupportedMediaType("/api/todos");
        Assert.Equal(ApiErrorTypes.UnsupportedMediaType, unsupported.Type);
        Assert.Equal(StatusCodes.Status415UnsupportedMediaType, unsupported.Status);
        Assert.Equal(ApiErrorCodes.UnsupportedMediaType, unsupported.ErrorCode);

        var serverError = ApiErrorResponse.InternalServerError("/api/todos");
        Assert.Equal(ApiErrorTypes.InternalServerError, serverError.Type);
        Assert.Equal(StatusCodes.Status500InternalServerError, serverError.Status);
        Assert.Equal(ApiErrorCodes.InternalServerError, serverError.ErrorCode);
    }

    [Fact]
    public void ApiErrorResponse_SerializesCamelCaseProblemJson()
    {
        var error = ApiErrorResponse.TodoNotFound(7, traceId: "trace-abc");

        var json = JsonSerializer.Serialize(error, _jsonOptions);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        Assert.Equal(ApiErrorTypes.NotFound, root.GetProperty("type").GetString());
        Assert.Equal("Todo item was not found.", root.GetProperty("title").GetString());
        Assert.Equal(404, root.GetProperty("status").GetInt32());
        Assert.Equal("No todo item exists with id 7.", root.GetProperty("detail").GetString());
        Assert.Equal("/api/todos/7", root.GetProperty("instance").GetString());
        Assert.Equal(ApiErrorCodes.TodoNotFound, root.GetProperty("errorCode").GetString());
        Assert.Equal("trace-abc", root.GetProperty("traceId").GetString());

        var roundTripped = JsonSerializer.Deserialize<ApiErrorResponse>(json, _jsonOptions);
        Assert.Equal(error, roundTripped);
    }

    [Fact]
    public void ApiValidationErrorResponse_SerializesCamelCaseFieldErrorKeys()
    {
        var response = ApiValidationErrorResponse.Create(
            new Dictionary<string, string[]>
            {
                ["Title"] = new[] { "Title is required." },
                ["Deadline"] = new[] { "Timestamp must include UTC 'Z' or an explicit offset." }
            },
            instance: TodoApiRoutes.Todos,
            traceId: "trace-val");

        var json = JsonSerializer.Serialize(response, _jsonOptions);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        Assert.Equal(400, root.GetProperty("status").GetInt32());
        Assert.Equal(ApiErrorCodes.ValidationError, root.GetProperty("errorCode").GetString());
        Assert.Equal(ApiErrorTypes.ValidationFailed, root.GetProperty("type").GetString());

        var errorsElement = root.GetProperty("errors");
        Assert.True(errorsElement.TryGetProperty("title", out var titleErrors));
        Assert.Equal("Title is required.", titleErrors[0].GetString());
        Assert.True(errorsElement.TryGetProperty("deadline", out var deadlineErrors));
        Assert.Equal("Timestamp must include UTC 'Z' or an explicit offset.", deadlineErrors[0].GetString());

        var roundTripped = JsonSerializer.Deserialize<ApiValidationErrorResponse>(json, _jsonOptions);
        Assert.NotNull(roundTripped);
        Assert.Equal(400, roundTripped.Status);
        Assert.Equal(ApiErrorCodes.ValidationError, roundTripped.ErrorCode);
        Assert.True(roundTripped.Errors.ContainsKey("title"));
        Assert.True(roundTripped.Errors.ContainsKey("deadline"));
    }
}
