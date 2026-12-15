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
/// Handles CRUD operations for Todo categories (<c>/api/categories</c>).
/// </summary>
[Authorize]
[ApiController]
[TodoValidationProblemFilter]
[Route(TodoApiRoutes.Categories)]
public sealed class CategoriesController : ControllerBase
{
    private readonly TodoDbContext _dbContext;

    public CategoriesController(TodoDbContext dbContext)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<CategoryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CategoryDto>>> GetAllAsync(CancellationToken cancellationToken)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var categories = await _dbContext.Categories
            .AsNoTracking()
            .Where(category => category.UserId == userId)
            .OrderBy(category => category.Name)
            .ThenBy(category => category.Id)
            .Select(category => new CategoryDto(category.Id, category.Name, category.Color))
            .ToListAsync(cancellationToken);

        return Ok(categories);
    }

    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(CategoryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CategoryDto>> GetByIdAsync(
        [FromRoute] [Range(TodoContractConstants.MinId, int.MaxValue)] int id,
        CancellationToken cancellationToken)
    {
        if (!this.TryGetAuthenticatedUserId(out var userId, out var unauthorizedResult))
        {
            return unauthorizedResult;
        }

        var category = await _dbContext.Categories
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == id && item.UserId == userId, cancellationToken);

        if (category is null)
        {
            return CreateProblemResult(
                ApiErrorResponse.CategoryNotFound(id, Request?.Path.Value, HttpContext?.TraceIdentifier));
        }

        return Ok(new CategoryDto(category.Id, category.Name, category.Color));
    }

    [HttpPost]
    [ProducesResponseType(typeof(CategoryDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CategoryDto>> CreateAsync(
        [FromBody] CreateCategoryRequest? request,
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
        var normalizedColor = string.IsNullOrWhiteSpace(request.Color) ? "#3b82f6" : request.Color.Trim();

        if (normalizedName.Length < TodoContractConstants.CategoryNameMinLength)
        {
            return BadRequest(ApiValidationErrorResponse.Create(
                new Dictionary<string, string[]> { ["name"] = ["Name is required."] },
                Request?.Path.Value,
                HttpContext?.TraceIdentifier));
        }

        var exists = await _dbContext.Categories
            .AnyAsync(c => c.UserId == userId && c.Name.ToLower() == normalizedName.ToLower(), cancellationToken);
        if (exists)
        {
            return CreateProblemResult(
                ApiErrorResponse.ConflictError(
                    $"Category '{normalizedName}' already exists.",
                    Request?.Path.Value,
                    HttpContext?.TraceIdentifier));
        }

        var category = new Category
        {
            Name = normalizedName,
            Color = normalizedColor,
            UserId = userId
        };

        _dbContext.Categories.Add(category);
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            return CreateProblemResult(
                ApiErrorResponse.ConflictError(
                    $"Category '{normalizedName}' already exists.",
                    Request?.Path.Value,
                    HttpContext?.TraceIdentifier));
        }

        var dto = new CategoryDto(category.Id, category.Name, category.Color);
        return Created(TodoApiRoutes.CategoryById(category.Id), dto);
    }

    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(CategoryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CategoryDto>> UpdateAsync(
        [FromRoute] [Range(TodoContractConstants.MinId, int.MaxValue)] int id,
        [FromBody] UpdateCategoryRequest? request,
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

        var category = await _dbContext.Categories
            .FirstOrDefaultAsync(item => item.Id == id && item.UserId == userId, cancellationToken);
        if (category is null)
        {
            return CreateProblemResult(
                ApiErrorResponse.CategoryNotFound(id, Request?.Path.Value, HttpContext?.TraceIdentifier));
        }

        var normalizedName = request.Name?.Trim() ?? string.Empty;
        var normalizedColor = string.IsNullOrWhiteSpace(request.Color) ? "#3b82f6" : request.Color.Trim();

        if (normalizedName.Length < TodoContractConstants.CategoryNameMinLength)
        {
            return BadRequest(ApiValidationErrorResponse.Create(
                new Dictionary<string, string[]> { ["name"] = ["Name is required."] },
                Request?.Path.Value,
                HttpContext?.TraceIdentifier));
        }

        var duplicateExists = await _dbContext.Categories
            .AnyAsync(c => c.UserId == userId && c.Id != id && c.Name.ToLower() == normalizedName.ToLower(), cancellationToken);
        if (duplicateExists)
        {
            return CreateProblemResult(
                ApiErrorResponse.ConflictError(
                    $"Category '{normalizedName}' already exists.",
                    Request?.Path.Value,
                    HttpContext?.TraceIdentifier));
        }

        category.Name = normalizedName;
        category.Color = normalizedColor;
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            return CreateProblemResult(
                ApiErrorResponse.ConflictError(
                    $"Category '{normalizedName}' already exists.",
                    Request?.Path.Value,
                    HttpContext?.TraceIdentifier));
        }

        return Ok(new CategoryDto(category.Id, category.Name, category.Color));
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

        var category = await _dbContext.Categories
            .FirstOrDefaultAsync(item => item.Id == id && item.UserId == userId, cancellationToken);
        if (category is null)
        {
            return CreateProblemResult(
                ApiErrorResponse.CategoryNotFound(id, Request?.Path.Value, HttpContext?.TraceIdentifier));
        }

        _dbContext.Categories.Remove(category);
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
