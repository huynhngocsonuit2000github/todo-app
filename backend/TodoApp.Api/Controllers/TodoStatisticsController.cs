using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TodoApp.Api.Configuration;
using TodoApp.Api.Contracts;
using TodoApp.Api.Services;

namespace TodoApp.Api.Controllers;

/// <summary>
/// Exposes the REST endpoint for aggregate todo statistics.
/// </summary>
[Authorize]
[ApiController]
[Route("api/todos/statistics")]
public sealed class TodoStatisticsController : ControllerBase
{
    private readonly ITodoStatisticsService _todoStatisticsService;

    public TodoStatisticsController(ITodoStatisticsService todoStatisticsService)
    {
        _todoStatisticsService = todoStatisticsService ?? throw new ArgumentNullException(nameof(todoStatisticsService));
    }

    /// <summary>
    /// Returns owner-scoped total, completed, remaining, and deadline-based counts for persisted todos.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(TodoStatisticsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<TodoStatisticsDto>> Get(CancellationToken cancellationToken)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var statistics = await _todoStatisticsService.GetStatisticsAsync(userId, cancellationToken);
        return Ok(statistics);
    }
}
