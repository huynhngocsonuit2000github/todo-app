using Microsoft.AspNetCore.Http;

namespace TodoApp.Api.Contracts;

/// <summary>
/// Stable machine-readable error codes emitted in RFC 7807 ProblemDetails error responses.
/// </summary>
public static class ApiErrorCodes
{
    public const string ValidationError = "VALIDATION_ERROR";
    public const string InvalidRequest = "INVALID_REQUEST";
    public const string TodoNotFound = "TODO_NOT_FOUND";
    public const string SubtaskNotFound = "SUBTASK_NOT_FOUND";
    public const string CategoryNotFound = "CATEGORY_NOT_FOUND";
    public const string TagNotFound = "TAG_NOT_FOUND";
    public const string Conflict = "CONFLICT";
    public const string Unauthorized = "UNAUTHORIZED";
    public const string Forbidden = "FORBIDDEN";
    public const string RateLimitExceeded = "RATE_LIMIT_EXCEEDED";
    public const string UnsupportedMediaType = "UNSUPPORTED_MEDIA_TYPE";
    public const string InternalServerError = "INTERNAL_SERVER_ERROR";
}

/// <summary>
/// Canonical RFC 7807 <c>type</c> URIs identifying TodoApp API error categories.
/// </summary>
public static class ApiErrorTypes
{
    public const string ValidationFailed = "https://todo-app.contracts/errors/validation-failed";
    public const string InvalidRequest = "https://todo-app.contracts/errors/invalid-request";
    public const string NotFound = "https://todo-app.contracts/errors/not-found";
    public const string Conflict = "https://todo-app.contracts/errors/conflict";
    public const string Unauthorized = "https://todo-app.contracts/errors/unauthorized";
    public const string Forbidden = "https://todo-app.contracts/errors/forbidden";
    public const string RateLimitExceeded = "https://todo-app.contracts/errors/rate-limit-exceeded";
    public const string UnsupportedMediaType = "https://todo-app.contracts/errors/unsupported-media-type";
    public const string InternalServerError = "https://todo-app.contracts/errors/internal-server-error";
}

/// <summary>
/// RFC 7807 <c>application/problem+json</c> error contract returned for non-2xx API responses.
/// </summary>
public record ApiErrorResponse
{
    public string Type { get; init; } = string.Empty;

    public string Title { get; init; } = string.Empty;

    public int Status { get; init; }

    public string? Detail { get; init; }

    public string? Instance { get; init; }

    public string? ErrorCode { get; init; }

    public string? TraceId { get; init; }

    public static ApiErrorResponse TodoNotFound(int id, string? instance = null, string? traceId = null) =>
        new()
        {
            Type = ApiErrorTypes.NotFound,
            Title = "Todo item was not found.",
            Status = StatusCodes.Status404NotFound,
            Detail = $"No todo item exists with id {id}.",
            Instance = instance ?? TodoApiRoutes.TodoById(id),
            ErrorCode = ApiErrorCodes.TodoNotFound,
            TraceId = traceId
        };

    public static ApiErrorResponse CategoryNotFound(int id, string? instance = null, string? traceId = null) =>
        new()
        {
            Type = ApiErrorTypes.NotFound,
            Title = "Category was not found.",
            Status = StatusCodes.Status404NotFound,
            Detail = $"No category exists with id {id}.",
            Instance = instance ?? TodoApiRoutes.CategoryById(id),
            ErrorCode = ApiErrorCodes.CategoryNotFound,
            TraceId = traceId
        };

    public static ApiErrorResponse TagNotFound(int id, string? instance = null, string? traceId = null) =>
        new()
        {
            Type = ApiErrorTypes.NotFound,
            Title = "Tag was not found.",
            Status = StatusCodes.Status404NotFound,
            Detail = $"No tag exists with id {id}.",
            Instance = instance ?? TodoApiRoutes.TagById(id),
            ErrorCode = ApiErrorCodes.TagNotFound,
            TraceId = traceId
        };

    public static ApiErrorResponse ConflictError(string detail, string? instance = null, string? traceId = null) =>
        new()
        {
            Type = ApiErrorTypes.Conflict,
            Title = "Resource conflict.",
            Status = StatusCodes.Status409Conflict,
            Detail = detail,
            Instance = instance,
            ErrorCode = ApiErrorCodes.Conflict,
            TraceId = traceId
        };

    public static ApiErrorResponse Unauthorized(string detail, string? instance = null, string? traceId = null) =>
        new()
        {
            Type = ApiErrorTypes.Unauthorized,
            Title = "Authentication required.",
            Status = StatusCodes.Status401Unauthorized,
            Detail = detail,
            Instance = instance,
            ErrorCode = ApiErrorCodes.Unauthorized,
            TraceId = traceId
        };

    public static ApiErrorResponse Forbidden(string detail, string? instance = null, string? traceId = null) =>
        new()
        {
            Type = ApiErrorTypes.Forbidden,
            Title = "Access forbidden.",
            Status = StatusCodes.Status403Forbidden,
            Detail = detail,
            Instance = instance,
            ErrorCode = ApiErrorCodes.Forbidden,
            TraceId = traceId
        };

    public static ApiErrorResponse RateLimitExceeded(string detail, string? instance = null, string? traceId = null) =>
        new()
        {
            Type = ApiErrorTypes.RateLimitExceeded,
            Title = "Too many requests.",
            Status = StatusCodes.Status429TooManyRequests,
            Detail = detail,
            Instance = instance,
            ErrorCode = ApiErrorCodes.RateLimitExceeded,
            TraceId = traceId
        };

    public static ApiErrorResponse SubtaskNotFound(int todoId, int subtaskId, string? instance = null, string? traceId = null) =>
        new()
        {
            Type = ApiErrorTypes.NotFound,
            Title = "Subtask item was not found.",
            Status = StatusCodes.Status404NotFound,
            Detail = $"No subtask item exists with id {subtaskId} for todo {todoId}.",
            Instance = instance ?? $"/api/todos/{todoId}/subtasks/{subtaskId}",
            ErrorCode = ApiErrorCodes.SubtaskNotFound,
            TraceId = traceId
        };

    public static ApiErrorResponse InvalidRequest(string detail, string? instance = null, string? traceId = null) =>
        new()
        {
            Type = ApiErrorTypes.InvalidRequest,
            Title = "The request is invalid.",
            Status = StatusCodes.Status400BadRequest,
            Detail = detail,
            Instance = instance,
            ErrorCode = ApiErrorCodes.InvalidRequest,
            TraceId = traceId
        };

    public static ApiErrorResponse UnsupportedMediaType(string? instance = null, string? traceId = null) =>
        new()
        {
            Type = ApiErrorTypes.UnsupportedMediaType,
            Title = "Unsupported Media Type.",
            Status = StatusCodes.Status415UnsupportedMediaType,
            Detail = "Request Content-Type must be application/json.",
            Instance = instance,
            ErrorCode = ApiErrorCodes.UnsupportedMediaType,
            TraceId = traceId
        };

    public static ApiErrorResponse InternalServerError(string? instance = null, string? traceId = null) =>
        new()
        {
            Type = ApiErrorTypes.InternalServerError,
            Title = "An unexpected error occurred.",
            Status = StatusCodes.Status500InternalServerError,
            Detail = "An unexpected server error occurred while processing the request.",
            Instance = instance,
            ErrorCode = ApiErrorCodes.InternalServerError,
            TraceId = traceId
        };
}

/// <summary>
/// RFC 7807 validation error response returned for <c>400 Bad Request</c> field and query validation failures.
/// </summary>
public sealed record ApiValidationErrorResponse : ApiErrorResponse
{
    public IReadOnlyDictionary<string, string[]> Errors { get; init; } =
        new Dictionary<string, string[]>();

    public static ApiValidationErrorResponse Create(
        IReadOnlyDictionary<string, string[]> errors,
        string? instance = null,
        string? traceId = null)
    {
        ArgumentNullException.ThrowIfNull(errors);

        return new ApiValidationErrorResponse
        {
            Type = ApiErrorTypes.ValidationFailed,
            Title = "One or more validation errors occurred.",
            Status = StatusCodes.Status400BadRequest,
            Detail = "See the errors property for field-level validation failures.",
            Instance = instance,
            ErrorCode = ApiErrorCodes.ValidationError,
            TraceId = traceId,
            Errors = new Dictionary<string, string[]>(errors)
        };
    }
}
