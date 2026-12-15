using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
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
    /// Returns persisted todo items matching optional search and status filter parameters.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(TodoListResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<TodoListResponse>> GetAll(
        [FromQuery] TodoQueryParameters query,
        CancellationToken cancellationToken)
    {
        var response = await _todoReadService.GetAllAsync(query, cancellationToken);
        return Ok(response);
    }

    /// <summary>
    /// Returns a single persisted todo item by identifier, or 404 when not found.
    /// </summary>
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(TodoItemDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TodoItemDto>> GetById(int id, CancellationToken cancellationToken)
    {
        if (id < TodoContractConstants.MinId)
        {
            return NotFound();
        }

        var todo = await _todoReadService.GetByIdAsync(id, cancellationToken);
        if (todo is null)
        {
            return NotFound();
        }

        return Ok(todo);
    }
}
