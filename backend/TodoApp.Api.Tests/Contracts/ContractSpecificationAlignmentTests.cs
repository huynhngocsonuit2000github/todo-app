using TodoApp.Api.Contracts;
using Xunit;

namespace TodoApp.Api.Tests.Contracts;

/// <summary>
/// Cross-artifact contract tests ensuring OpenAPI, Markdown documentation, TypeScript types,
/// and C# contract definitions remain aligned.
/// </summary>
public sealed class ContractSpecificationAlignmentTests
{
    private static string FindRepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "TodoApp.sln")))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        throw new InvalidOperationException("Could not locate repository root containing TodoApp.sln.");
    }

    [Fact]
    public void SharedContractArtifacts_Exist()
    {
        var root = FindRepositoryRoot();

        Assert.True(File.Exists(Path.Combine(root, "contracts", "openapi.yaml")));
        Assert.True(File.Exists(Path.Combine(root, "contracts", "README.md")));
        Assert.True(File.Exists(Path.Combine(root, "contracts", "todo-api.types.ts")));
    }

    [Fact]
    public void OpenApiSpecification_DocumentsAllApprovedEndpointsSchemasAndErrors()
    {
        var root = FindRepositoryRoot();
        var openApi = File.ReadAllText(Path.Combine(root, "contracts", "openapi.yaml"));

        var requiredTokens = new[]
        {
            "openapi: 3.0.3",
            "/api/auth/register:",
            "/api/auth/login:",
            "/api/auth/refresh:",
            "/api/auth/logout:",
            "/api/auth/me:",
            "/api/account/me:",
            "/api/account/profile:",
            "/api/account/change-password:",
            "/health:",
            "/api/health:",
            "/api/todos:",
            "/api/todos/statistics:",
            "/api/todos/{id}:",
            "/api/todos/{id}/completion:",
            "/api/todos/{id}/status:",
            "/api/todos/{todoId}/subtasks:",
            "/api/todos/{todoId}/subtasks/{subtaskId}:",
            "/api/todos/{todoId}/subtasks/{subtaskId}/completion:",
            "/api/projects/{projectId}/reports/dashboard:",
            "/api/projects/{projectId}/reports/sprints/{sprintId}:",
            "/api/projects/{projectId}/reports/workload:",
            "RegisterRequest:",
            "LoginRequest:",
            "AuthUserDto:",
            "AuthSessionResponse:",
            "AccountProfileDto:",
            "UpdateProfileRequest:",
            "ChangePasswordRequest:",
            "ChangePasswordResponse:",
            "HealthStatusResponse:",
            "TodoItemDto:",
            "CreateTodoRequest:",
            "UpdateTodoRequest:",
            "UpdateTodoCompletionRequest:",
            "UpdateTodoStatusRequest:",
            "TodoStatus:",
            "SubtaskItemDto:",
            "SubtaskListResponse:",
            "CreateSubtaskRequest:",
            "UpdateSubtaskRequest:",
            "UpdateSubtaskCompletionRequest:",
            "TodoListResponse:",
            "TodoStatisticsDto:",
            "ProjectProgressMetricsDto:",
            "SprintProgressReportDto:",
            "MemberWorkloadDto:",
            "UnassignedWorkloadDto:",
            "ProjectWorkloadSummaryDto:",
            "ProjectDashboardReportDto:",
            "TodoCompletionFilter:",
            "TodoPriority:",
            "TodoPriorityFilter:",
            "TodoDeadlineFilter:",
            "TodoDeadlineStatus:",
            "TodoSortField:",
            "SortDirection:",
            "ApiErrorResponse:",
            "ApiValidationErrorResponse:",
            ApiErrorCodes.ValidationError,
            ApiErrorCodes.InvalidRequest,
            ApiErrorCodes.TodoNotFound,
            ApiErrorCodes.Unauthorized,
            ApiErrorCodes.Forbidden,
            ApiErrorCodes.RateLimitExceeded,
            ApiErrorCodes.UnsupportedMediaType,
            ApiErrorCodes.InternalServerError,
            ApiErrorTypes.ValidationFailed,
            ApiErrorTypes.NotFound
        };

        foreach (var token in requiredTokens)
        {
            Assert.Contains(token, openApi);
        }

        Assert.Contains("securitySchemes:", openApi);
        Assert.Contains("bearerAuth:", openApi);
    }

    [Fact]
    public void TypeScriptContracts_MirrorBackendRoutesLimitsAndErrorCodes()
    {
        var root = FindRepositoryRoot();
        var tsContracts = File.ReadAllText(Path.Combine(root, "contracts", "todo-api.types.ts"));

        var requiredTokens = new[]
        {
            TodoApiRoutes.HealthPlain,
            TodoApiRoutes.Health,
            TodoApiRoutes.AuthRegister,
            TodoApiRoutes.AuthLogin,
            TodoApiRoutes.AuthRefresh,
            TodoApiRoutes.AuthLogout,
            TodoApiRoutes.AuthMe,
            TodoApiRoutes.AccountMe,
            TodoApiRoutes.AccountProfile,
            TodoApiRoutes.AccountChangePassword,
            TodoApiRoutes.Todos,
            TodoApiRoutes.Statistics,
            $"titleMaxLength: {TodoContractConstants.TitleMaxLength}",
            $"descriptionMaxLength: {TodoContractConstants.DescriptionMaxLength}",
            $"searchMaxLength: {TodoContractConstants.SearchMaxLength}",
            $"displayNameMaxLength: {TodoContractConstants.DisplayNameMaxLength}",
            $"phoneNumberMaxLength: {TodoContractConstants.PhoneNumberMaxLength}",
            ApiErrorCodes.ValidationError,
            ApiErrorCodes.InvalidRequest,
            ApiErrorCodes.TodoNotFound,
            ApiErrorCodes.Unauthorized,
            ApiErrorCodes.Forbidden,
            ApiErrorCodes.RateLimitExceeded,
            ApiErrorCodes.UnsupportedMediaType,
            ApiErrorCodes.InternalServerError,
            "export interface RegisterRequest",
            "export interface LoginRequest",
            "export interface AuthUserDto",
            "export interface AuthSessionResponse",
            "export interface AccountProfileDto",
            "export interface UpdateProfileRequest",
            "export interface ChangePasswordRequest",
            "export interface ChangePasswordResponse",
            "export interface TodoItemDto",
            "export type TodoPriority =",
            "export type TodoPriorityFilter =",
            "export interface CreateTodoRequest",
            "export interface UpdateTodoRequest",
            "export interface UpdateTodoCompletionRequest",
            "export interface TodoQueryParameters",
            "export interface TodoListResponse",
            "export interface TodoStatisticsDto",
            "export interface ProjectProgressMetricsDto",
            "export interface SprintProgressReportDto",
            "export interface MemberWorkloadDto",
            "export interface UnassignedWorkloadDto",
            "export interface ProjectWorkloadSummaryDto",
            "export interface ProjectDashboardReportDto",
            "export interface ApiErrorResponse",
            "export interface ApiValidationErrorResponse",
            "export function computeTodoDeadlineStatus"
        };

        foreach (var token in requiredTokens)
        {
            Assert.Contains(token, tsContracts);
        }
    }
}
