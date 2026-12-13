namespace TodoApp.Api.Contracts;

/// <summary>
/// Canonical REST route constants shared across backend controllers and tests.
/// </summary>
public static class TodoApiRoutes
{
    public const string HealthPlain = "/health";
    public const string Health = "/api/health";
    public const string Todos = "/api/todos";
    public const string TodoByIdTemplate = "/api/todos/{id:int}";
    public const string TodoCompletionTemplate = "/api/todos/{id:int}/completion";
    public const string Statistics = "/api/todos/statistics";

    public static string TodoById(int id) => $"{Todos}/{id}";

    public static string TodoCompletion(int id) => $"{Todos}/{id}/completion";
}

/// <summary>
/// Shared validation limits and contract constants for Todo operations.
/// </summary>
public static class TodoContractConstants
{
    public const int MinId = 1;
    public const int TitleMinLength = 1;
    public const int TitleMaxLength = 200;
    public const int DescriptionMaxLength = 2000;
    public const int SearchMaxLength = 200;
}
