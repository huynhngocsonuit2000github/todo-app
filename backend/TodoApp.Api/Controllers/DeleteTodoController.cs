using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TodoApp.Api.Configuration;
using TodoApp.Api.Contracts;
using TodoApp.Api.Persistence;

namespace TodoApp.Api.Controllers;

/// <summary>
/// Handles permanent deletion of existing Todo items (<c>DELETE /api/todos/{id}</c>).
/// </summary>
[Authorize]
[ApiController]
[TodoValidationProblemFilter]
public sealed class DeleteTodoController : ControllerBase
{
    private readonly TodoDbContext _dbContext;

    public DeleteTodoController(TodoDbContext dbContext)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    /// <summary>
    /// Permanently deletes the Todo item identified by <paramref name="id"/>.
    /// </summary>
    [HttpDelete(TodoApiRoutes.TodoByIdTemplate)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiValidationErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(
        [FromRoute]
        [Range(TodoContractConstants.MinId, int.MaxValue, ErrorMessage = "Id must be a positive integer.")]
        int id,
        CancellationToken cancellationToken)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var instance = Request?.Path.Value;
        var traceId = Activity.Current?.Id ?? HttpContext?.TraceIdentifier;

        var todo = await _dbContext.Todos
            .FirstOrDefaultAsync(item => item.Id == id && item.UserId == userId, cancellationToken);

        if (todo is null)
        {
            return CreateProblemResult(
                ApiErrorResponse.TodoNotFound(id, instance, traceId));
        }

        _dbContext.Todos.Remove(todo);

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return CreateProblemResult(
                ApiErrorResponse.TodoNotFound(id, instance, traceId));
        }

        return NoContent();
    }

    private static ObjectResult CreateProblemResult(ApiErrorResponse error) =>
        new(error)
        {
            StatusCode = error.Status,
            ContentTypes = { "application/problem+json" }
        };
}
