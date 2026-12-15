namespace TodoApp.Api.Configuration;

/// <summary>
/// Middleware and endpoint pipeline configuration extensions.
/// </summary>
public static class WebApplicationExtensions
{
    /// <summary>
    /// Configures exception handling, CORS, rate limiting, authentication, authorization,
    /// health checks, and controller routing.
    /// </summary>
    public static WebApplication UseApiConfiguration(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.UseExceptionHandler();
        app.UseCors(ApiOptions.CorsPolicyName);
        app.UseRateLimiter();
        app.UseAuthentication();
        app.UseAuthorization();

        app.MapHealthChecks("/health");
        app.MapControllers();

        return app;
    }
}
