using System.ComponentModel.DataAnnotations;
using TodoApp.Api.Contracts;
using Xunit;

namespace TodoApp.Api.Tests.Contracts;

/// <summary>
/// Validation contract tests verifying DataAnnotations and cross-field rules on Todo request/query DTOs.
/// </summary>
public sealed class TodoContractValidationTests
{
    private static List<ValidationResult> Validate(object instance)
    {
        var results = new List<ValidationResult>();
        var context = new ValidationContext(instance);
        Validator.TryValidateObject(instance, context, results, validateAllProperties: true);
        return results;
    }

    [Fact]
    public void CreateTodoRequest_ValidPayloads_PassValidation()
    {
        var minimal = new CreateTodoRequest
        {
            Title = "A"
        };

        var boundary = new CreateTodoRequest
        {
            Title = new string('t', TodoContractConstants.TitleMaxLength),
            Description = new string('d', TodoContractConstants.DescriptionMaxLength),
            Deadline = new DateTime(2026, 12, 20, 18, 0, 0, DateTimeKind.Utc)
        };

        Assert.Empty(Validate(minimal));
        Assert.Empty(Validate(boundary));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void CreateTodoRequest_BlankTitle_FailsValidation(string blankTitle)
    {
        var request = new CreateTodoRequest
        {
            Title = blankTitle
        };

        var errors = Validate(request);

        Assert.Contains(errors, error => error.MemberNames.Contains(nameof(CreateTodoRequest.Title)));
    }

    [Fact]
    public void CreateTodoRequest_ExceedingLengthLimits_FailsValidation()
    {
        var request = new CreateTodoRequest
        {
            Title = new string('t', TodoContractConstants.TitleMaxLength + 1),
            Description = new string('d', TodoContractConstants.DescriptionMaxLength + 1)
        };

        var errors = Validate(request);

        Assert.Contains(errors, error => error.MemberNames.Contains(nameof(CreateTodoRequest.Title)));
        Assert.Contains(errors, error => error.MemberNames.Contains(nameof(CreateTodoRequest.Description)));
    }

    [Fact]
    public void UpdateTodoRequest_MissingIsCompleted_FailsValidation()
    {
        var request = new UpdateTodoRequest
        {
            Title = "Valid title",
            Description = "Optional description",
            IsCompleted = null
        };

        var errors = Validate(request);

        Assert.Contains(errors, error => error.MemberNames.Contains(nameof(UpdateTodoRequest.IsCompleted)));
    }

    [Fact]
    public void UpdateTodoRequest_ValidPayload_PassesValidation()
    {
        var request = new UpdateTodoRequest
        {
            Title = "Updated task",
            Description = null,
            IsCompleted = true,
            Deadline = null
        };

        Assert.Empty(Validate(request));
    }

    [Fact]
    public void UpdateTodoCompletionRequest_RequiresIsCompleted()
    {
        var missing = new UpdateTodoCompletionRequest { IsCompleted = null };
        var completed = new UpdateTodoCompletionRequest { IsCompleted = true };
        var active = new UpdateTodoCompletionRequest { IsCompleted = false };

        var missingErrors = Validate(missing);
        Assert.Contains(missingErrors, error => error.MemberNames.Contains(nameof(UpdateTodoCompletionRequest.IsCompleted)));
        Assert.Empty(Validate(completed));
        Assert.Empty(Validate(active));
    }

    [Fact]
    public void TodoQueryParameters_ValidDefaultsAndBoundaries_PassValidation()
    {
        var defaults = new TodoQueryParameters();
        var equalRange = new TodoQueryParameters
        {
            Search = new string('s', TodoContractConstants.SearchMaxLength),
            Status = TodoCompletionFilter.Active,
            Deadline = TodoDeadlineFilter.Upcoming,
            DeadlineFrom = new DateTime(2026, 12, 20, 0, 0, 0, DateTimeKind.Utc),
            DeadlineTo = new DateTime(2026, 12, 20, 0, 0, 0, DateTimeKind.Utc),
            SortBy = TodoSortField.Deadline,
            SortDirection = SortDirection.Asc
        };

        Assert.Empty(Validate(defaults));
        Assert.Empty(Validate(equalRange));
    }

    [Fact]
    public void TodoQueryParameters_SearchExceedingLimit_FailsValidation()
    {
        var invalid = new TodoQueryParameters
        {
            Search = new string('s', TodoContractConstants.SearchMaxLength + 1)
        };

        var errors = Validate(invalid);

        Assert.Contains(errors, error => error.MemberNames.Contains(nameof(TodoQueryParameters.Search)));
    }

    [Fact]
    public void TodoQueryParameters_DeadlineFromAfterDeadlineTo_FailsValidation()
    {
        var invalid = new TodoQueryParameters
        {
            DeadlineFrom = new DateTime(2026, 12, 21, 0, 0, 0, DateTimeKind.Utc),
            DeadlineTo = new DateTime(2026, 12, 20, 23, 59, 59, DateTimeKind.Utc)
        };

        var errors = Validate(invalid);

        Assert.Contains(
            errors,
            error => error.MemberNames.Contains(nameof(TodoQueryParameters.DeadlineFrom))
                && error.MemberNames.Contains(nameof(TodoQueryParameters.DeadlineTo)));
    }
}
