namespace TodoApp.Api.Contracts;

/// <summary>
/// Canonical REST route constants shared across backend controllers and tests.
/// </summary>
public static class TodoApiRoutes
{
    public const string HealthPlain = "/health";
    public const string Health = "/api/health";
    public const string Todos = "/api/todos";
    public const string TodoByIdTemplate = "/api/todos/{id}";
    public const string TodoCompletionTemplate = "/api/todos/{id}/completion";
    public const string TodoStatusTemplate = "/api/todos/{id}/status";
    public const string Statistics = "/api/todos/statistics";
    public const string Categories = "/api/categories";
    public const string CategoryByIdTemplate = "/api/categories/{id}";
    public const string Tags = "/api/tags";
    public const string TagByIdTemplate = "/api/tags/{id}";
    public const string Auth = "/api/auth";
    public const string AuthRegister = "/api/auth/register";
    public const string AuthLogin = "/api/auth/login";
    public const string AuthRefresh = "/api/auth/refresh";
    public const string AuthLogout = "/api/auth/logout";
    public const string AuthMe = "/api/auth/me";
    public const string Account = "/api/account";
    public const string AccountMe = "/api/account/me";
    public const string AccountProfile = "/api/account/profile";
    public const string AccountChangePassword = "/api/account/change-password";

    public static string TodoById(int id) => $"{Todos}/{id}";

    public static string TodoCompletion(int id) => $"{Todos}/{id}/completion";

    public static string TodoStatus(int id) => $"{Todos}/{id}/status";

    public static string CategoryById(int id) => $"{Categories}/{id}";

    public static string TagById(int id) => $"{Tags}/{id}";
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
    public const int CategoryNameMinLength = 1;
    public const int CategoryNameMaxLength = 100;
    public const int TagNameMinLength = 1;
    public const int TagNameMaxLength = 100;
    public const int ColorMaxLength = 20;
    public const int EmailMaxLength = 256;
    public const int DisplayNameMaxLength = 100;
    public const int PhoneNumberMaxLength = 32;
    public const int PasswordMinLength = 8;
    public const int PasswordMaxLength = 128;
}
