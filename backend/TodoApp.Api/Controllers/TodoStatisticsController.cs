using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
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
    /// Returns global total, completed, remaining, and deadline-based counts for persisted todos.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(TodoStatisticsDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<TodoStatisticsDto>> Get(CancellationToken cancellationToken)
    {
        var statistics = await _todoStatisticsService.GetStatisticsAsync(cancellationToken);
        return Ok(statistics);
    }
}
