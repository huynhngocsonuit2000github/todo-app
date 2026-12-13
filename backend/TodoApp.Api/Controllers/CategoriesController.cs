using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TodoApp.Api.Contracts;
using TodoApp.Api.Entities;
using TodoApp.Api.Persistence;

namespace TodoApp.Api.Controllers;

/// <summary>
/// Handles CRUD operations for Todo categories (<c>/api/categories</c>).
/// </summary>
[ApiController]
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
        var categories = await _dbContext.Categories
            .AsNoTracking()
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
        var category = await _dbContext.Categories
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);

        if (category is null)
        {
            return NotFound();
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
        if (request is null)
        {
            ModelState.AddModelError(string.Empty, "Request body is required.");
            return ValidationProblem(ModelState);
        }

        var normalizedName = request.Name?.Trim() ?? string.Empty;
        var normalizedColor = string.IsNullOrWhiteSpace(request.Color) ? "#3b82f6" : request.Color.Trim();

        if (normalizedName.Length < TodoContractConstants.CategoryNameMinLength)
        {
            ModelState.AddModelError(nameof(CreateCategoryRequest.Name), "Name is required.");
            return ValidationProblem(ModelState);
        }

        var exists = await _dbContext.Categories
            .AnyAsync(c => c.Name.ToLower() == normalizedName.ToLower(), cancellationToken);
        if (exists)
        {
            return Conflict(new { message = $"Category '{normalizedName}' already exists." });
        }

        var category = new Category
        {
            Name = normalizedName,
            Color = normalizedColor
        };

        _dbContext.Categories.Add(category);
        await _dbContext.SaveChangesAsync(cancellationToken);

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
        if (request is null)
        {
            ModelState.AddModelError(string.Empty, "Request body is required.");
            return ValidationProblem(ModelState);
        }

        var category = await _dbContext.Categories
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (category is null)
        {
            return NotFound();
        }

        var normalizedName = request.Name?.Trim() ?? string.Empty;
        var normalizedColor = string.IsNullOrWhiteSpace(request.Color) ? "#3b82f6" : request.Color.Trim();

        if (normalizedName.Length < TodoContractConstants.CategoryNameMinLength)
        {
            ModelState.AddModelError(nameof(UpdateCategoryRequest.Name), "Name is required.");
            return ValidationProblem(ModelState);
        }

        var duplicateExists = await _dbContext.Categories
            .AnyAsync(c => c.Id != id && c.Name.ToLower() == normalizedName.ToLower(), cancellationToken);
        if (duplicateExists)
        {
            return Conflict(new { message = $"Category '{normalizedName}' already exists." });
        }

        category.Name = normalizedName;
        category.Color = normalizedColor;
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Ok(new CategoryDto(category.Id, category.Name, category.Color));
    }

    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteAsync(
        [FromRoute] [Range(TodoContractConstants.MinId, int.MaxValue)] int id,
        CancellationToken cancellationToken)
    {
        var category = await _dbContext.Categories
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (category is null)
        {
            return NotFound();
        }

        _dbContext.Categories.Remove(category);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return NoContent();
    }
}
