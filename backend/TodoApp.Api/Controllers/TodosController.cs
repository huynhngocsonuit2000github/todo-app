using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TodoApp.Api.Configuration;
using TodoApp.Api.Contracts;
using TodoApp.Api.Services;

namespace TodoApp.Api.Controllers;

/// <summary>
/// Exposes REST endpoints for reading persisted todo items.
/// </summary>
[Authorize]
[ApiController]
[Route("api/todos")]
public sealed class TodosController : ControllerBase
{
    private readonly ITodoReadService _todoReadService;

    public TodosController(ITodoReadService todoReadService)
    {
        _todoReadService = todoReadService ?? throw new ArgumentNullException(nameof(todoReadService));
    }

    /// <summary>
    /// Returns persisted todo items owned by the authenticated user matching optional search and status filter parameters.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(TodoListResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<TodoListResponse>> GetAll(
        [FromQuery] TodoQueryParameters query,
        CancellationToken cancellationToken)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var response = await _todoReadService.GetAllAsync(userId, query, cancellationToken);
        return Ok(response);
    }

    /// <summary>
    /// Returns a single persisted todo item owned by the authenticated user by identifier, or 404 when not found.
    /// </summary>
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(TodoItemDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TodoItemDto>> GetById(int id, CancellationToken cancellationToken)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        if (id < TodoContractConstants.MinId)
        {
            return NotFound();
        }

        var todo = await _todoReadService.GetByIdAsync(userId, id, cancellationToken);
        if (todo is null)
        {
            return NotFound();
        }

        return Ok(todo);
    }
}
