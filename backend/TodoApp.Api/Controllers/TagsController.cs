using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TodoApp.Api.Configuration;
using TodoApp.Api.Contracts;
using TodoApp.Api.Entities;
using TodoApp.Api.Persistence;

namespace TodoApp.Api.Controllers;

/// <summary>
/// Handles CRUD operations for Todo tags (<c>/api/tags</c>).
/// </summary>
[Authorize]
[ApiController]
[TodoValidationProblemFilter]
[Route(TodoApiRoutes.Tags)]
public sealed class TagsController : ControllerBase
{
    private readonly TodoDbContext _dbContext;

    public TagsController(TodoDbContext dbContext)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<TagDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<TagDto>>> GetAllAsync(CancellationToken cancellationToken)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var tags = await _dbContext.Tags
            .AsNoTracking()
            .Where(tag => tag.UserId == userId)
            .OrderBy(tag => tag.Name)
            .ThenBy(tag => tag.Id)
            .Select(tag => new TagDto(tag.Id, tag.Name, tag.Color))
            .ToListAsync(cancellationToken);

        return Ok(tags);
    }

    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(TagDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TagDto>> GetByIdAsync(
        [FromRoute] [Range(TodoContractConstants.MinId, int.MaxValue)] int id,
        CancellationToken cancellationToken)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var tag = await _dbContext.Tags
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == id && item.UserId == userId, cancellationToken);

        if (tag is null)
        {
            return CreateProblemResult(
                ApiErrorResponse.TagNotFound(id, Request?.Path.Value, HttpContext?.TraceIdentifier));
        }

        return Ok(new TagDto(tag.Id, tag.Name, tag.Color));
    }

    [HttpPost]
    [ProducesResponseType(typeof(TagDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<TagDto>> CreateAsync(
        [FromBody] CreateTagRequest? request,
        CancellationToken cancellationToken)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        if (request is null)
        {
            return BadRequest(ApiValidationErrorResponse.Create(
                new Dictionary<string, string[]> { [""] = ["Request body is required."] },
                Request?.Path.Value,
                HttpContext?.TraceIdentifier));
        }

        var normalizedName = request.Name?.Trim() ?? string.Empty;
        var normalizedColor = string.IsNullOrWhiteSpace(request.Color) ? "#10b981" : request.Color.Trim();

        if (normalizedName.Length < TodoContractConstants.TagNameMinLength)
        {
            return BadRequest(ApiValidationErrorResponse.Create(
                new Dictionary<string, string[]> { ["name"] = ["Name is required."] },
                Request?.Path.Value,
                HttpContext?.TraceIdentifier));
        }

        var exists = await _dbContext.Tags
            .AnyAsync(t => t.UserId == userId && t.Name.ToLower() == normalizedName.ToLower(), cancellationToken);
        if (exists)
        {
            return CreateProblemResult(
                ApiErrorResponse.ConflictError(
                    $"Tag '{normalizedName}' already exists.",
                    Request?.Path.Value,
                    HttpContext?.TraceIdentifier));
        }

        var tag = new Tag
        {
            Name = normalizedName,
            Color = normalizedColor,
            UserId = userId
        };

        _dbContext.Tags.Add(tag);
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            return CreateProblemResult(
                ApiErrorResponse.ConflictError(
                    $"Tag '{normalizedName}' already exists.",
                    Request?.Path.Value,
                    HttpContext?.TraceIdentifier));
        }

        var dto = new TagDto(tag.Id, tag.Name, tag.Color);
        return Created(TodoApiRoutes.TagById(tag.Id), dto);
    }

    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(TagDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<TagDto>> UpdateAsync(
        [FromRoute] [Range(TodoContractConstants.MinId, int.MaxValue)] int id,
        [FromBody] UpdateTagRequest? request,
        CancellationToken cancellationToken)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        if (request is null)
        {
            return BadRequest(ApiValidationErrorResponse.Create(
                new Dictionary<string, string[]> { [""] = ["Request body is required."] },
                Request?.Path.Value,
                HttpContext?.TraceIdentifier));
        }

        var tag = await _dbContext.Tags
            .FirstOrDefaultAsync(item => item.Id == id && item.UserId == userId, cancellationToken);
        if (tag is null)
        {
            return CreateProblemResult(
                ApiErrorResponse.TagNotFound(id, Request?.Path.Value, HttpContext?.TraceIdentifier));
        }

        var normalizedName = request.Name?.Trim() ?? string.Empty;
        var normalizedColor = string.IsNullOrWhiteSpace(request.Color) ? "#10b981" : request.Color.Trim();

        if (normalizedName.Length < TodoContractConstants.TagNameMinLength)
        {
            return BadRequest(ApiValidationErrorResponse.Create(
                new Dictionary<string, string[]> { ["name"] = ["Name is required."] },
                Request?.Path.Value,
                HttpContext?.TraceIdentifier));
        }

        var duplicateExists = await _dbContext.Tags
            .AnyAsync(t => t.UserId == userId && t.Id != id && t.Name.ToLower() == normalizedName.ToLower(), cancellationToken);
        if (duplicateExists)
        {
            return CreateProblemResult(
                ApiErrorResponse.ConflictError(
                    $"Tag '{normalizedName}' already exists.",
                    Request?.Path.Value,
                    HttpContext?.TraceIdentifier));
        }

        tag.Name = normalizedName;
        tag.Color = normalizedColor;
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            return CreateProblemResult(
                ApiErrorResponse.ConflictError(
                    $"Tag '{normalizedName}' already exists.",
                    Request?.Path.Value,
                    HttpContext?.TraceIdentifier));
        }

        return Ok(new TagDto(tag.Id, tag.Name, tag.Color));
    }

    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteAsync(
        [FromRoute] [Range(TodoContractConstants.MinId, int.MaxValue)] int id,
        CancellationToken cancellationToken)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var tag = await _dbContext.Tags
            .FirstOrDefaultAsync(item => item.Id == id && item.UserId == userId, cancellationToken);
        if (tag is null)
        {
            return CreateProblemResult(
                ApiErrorResponse.TagNotFound(id, Request?.Path.Value, HttpContext?.TraceIdentifier));
        }

        _dbContext.Tags.Remove(tag);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return NoContent();
    }

    private ObjectResult CreateProblemResult(ApiErrorResponse error) =>
        new(error)
        {
            StatusCode = error.Status,
            ContentTypes = { "application/problem+json" }
        };
}
