using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Primitives;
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
            Deadline = new DateTime(2026, 12, 20, 18, 0, 0, DateTimeKind.Utc),
            Priority = TodoPriority.High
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

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void UpdateTodoRequest_BlankTitle_FailsValidation(string blankTitle)
    {
        var request = new UpdateTodoRequest
        {
            Title = blankTitle,
            IsCompleted = false
        };

        var errors = Validate(request);

        Assert.Contains(errors, error => error.MemberNames.Contains(nameof(UpdateTodoRequest.Title)));
    }

    [Fact]
    public void UpdateTodoRequest_ExceedingLengthLimits_FailsValidation()
    {
        var request = new UpdateTodoRequest
        {
            Title = new string('t', TodoContractConstants.TitleMaxLength + 1),
            Description = new string('d', TodoContractConstants.DescriptionMaxLength + 1),
            IsCompleted = true
        };

        var errors = Validate(request);

        Assert.Contains(errors, error => error.MemberNames.Contains(nameof(UpdateTodoRequest.Title)));
        Assert.Contains(errors, error => error.MemberNames.Contains(nameof(UpdateTodoRequest.Description)));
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

    [Fact]
    public void TodoQueryParameters_UndefinedEnumValues_FailValidation()
    {
        var invalid = new TodoQueryParameters
        {
            Status = (TodoCompletionFilter)999,
            Priority = (TodoPriorityFilter)999,
            Deadline = (TodoDeadlineFilter)999,
            SortBy = (TodoSortField)42,
            SortDirection = (SortDirection)99
        };

        var errors = Validate(invalid);

        Assert.Contains(errors, error => error.MemberNames.Contains(nameof(TodoQueryParameters.Status)));
        Assert.Contains(errors, error => error.MemberNames.Contains(nameof(TodoQueryParameters.Priority)));
        Assert.Contains(errors, error => error.MemberNames.Contains(nameof(TodoQueryParameters.Deadline)));
        Assert.Contains(errors, error => error.MemberNames.Contains(nameof(TodoQueryParameters.SortBy)));
        Assert.Contains(errors, error => error.MemberNames.Contains(nameof(TodoQueryParameters.SortDirection)));
    }

    [Fact]
    public void Requests_UndefinedPriorityEnumValues_FailValidation()
    {
        var createErrors = Validate(new CreateTodoRequest
        {
            Title = "Valid title",
            Priority = (TodoPriority)99
        });
        var updateErrors = Validate(new UpdateTodoRequest
        {
            Title = "Valid title",
            IsCompleted = false,
            Priority = (TodoPriority)99
        });

        Assert.Contains(createErrors, error => error.MemberNames.Contains(nameof(CreateTodoRequest.Priority)));
        Assert.Contains(updateErrors, error => error.MemberNames.Contains(nameof(UpdateTodoRequest.Priority)));
    }

    [Fact]
    public void TodoQueryParameters_UnspecifiedDeadlineKind_FailsValidation()
    {
        var invalidFrom = new TodoQueryParameters
        {
            DeadlineFrom = new DateTime(2026, 12, 20, 18, 30, 0, DateTimeKind.Unspecified)
        };
        var invalidTo = new TodoQueryParameters
        {
            DeadlineTo = new DateTime(2026, 12, 20, 18, 30, 0, DateTimeKind.Unspecified)
        };

        Assert.Contains(
            Validate(invalidFrom),
            error => error.MemberNames.Contains(nameof(TodoQueryParameters.DeadlineFrom)));
        Assert.Contains(
            Validate(invalidTo),
            error => error.MemberNames.Contains(nameof(TodoQueryParameters.DeadlineTo)));
    }

    [Fact]
    public void TodoQueryParameters_DeadlineRangeProperties_UseUtcDateTimeModelBinder()
    {
        var fromAttr = typeof(TodoQueryParameters)
            .GetProperty(nameof(TodoQueryParameters.DeadlineFrom))!
            .GetCustomAttributes(typeof(ModelBinderAttribute), inherit: false)
            .Cast<ModelBinderAttribute>()
            .Single();
        var toAttr = typeof(TodoQueryParameters)
            .GetProperty(nameof(TodoQueryParameters.DeadlineTo))!
            .GetCustomAttributes(typeof(ModelBinderAttribute), inherit: false)
            .Cast<ModelBinderAttribute>()
            .Single();

        Assert.Equal(typeof(UtcDateTimeModelBinder), fromAttr.BinderType);
        Assert.Equal(typeof(UtcDateTimeModelBinder), toAttr.BinderType);
    }

    [Theory]
    [InlineData("2026-12-20T18:30:00Z", 2026, 12, 20, 18, 30, 0)]
    [InlineData("2026-12-20T20:30:00+02:00", 2026, 12, 20, 18, 30, 0)]
    [InlineData("2026-12-20T13:30:00-05:00", 2026, 12, 20, 18, 30, 0)]
    public async Task UtcDateTimeModelBinder_ValidTimestamps_BindToUtc(
        string rawValue,
        int year,
        int month,
        int day,
        int hour,
        int minute,
        int second)
    {
        var context = await BindQueryTimestampAsync(nameof(TodoQueryParameters.DeadlineFrom), rawValue);

        Assert.Equal(0, context.ModelState.ErrorCount);
        Assert.True(context.Result.IsModelSet);
        var bound = Assert.IsType<DateTime>(context.Result.Model);
        Assert.Equal(DateTimeKind.Utc, bound.Kind);
        Assert.Equal(new DateTime(year, month, day, hour, minute, second, DateTimeKind.Utc), bound);
    }

    [Theory]
    [InlineData("2026-12-20")]
    [InlineData("2026-12-20T18:30:00")]
    [InlineData("   ")]
    [InlineData("not-a-date")]
    public async Task UtcDateTimeModelBinder_NaiveOrInvalidTimestamps_AddModelError(string rawValue)
    {
        var context = await BindQueryTimestampAsync(nameof(TodoQueryParameters.DeadlineTo), rawValue);

        Assert.False(context.ModelState.IsValid);
        Assert.False(context.Result.IsModelSet);
        Assert.True(context.ModelState.ContainsKey(nameof(TodoQueryParameters.DeadlineTo)));
    }

    [Fact]
    public async Task UtcDateTimeModelBinder_OmittedOrEmptyNullableQueryValue_DoesNotFail()
    {
        var omitted = await BindQueryTimestampAsync(
            nameof(TodoQueryParameters.DeadlineFrom),
            rawValue: null,
            includeParameter: false);
        Assert.True(omitted.ModelState.IsValid);
        Assert.False(omitted.Result.IsModelSet);

        var empty = await BindQueryTimestampAsync(nameof(TodoQueryParameters.DeadlineFrom), string.Empty);
        Assert.Equal(0, empty.ModelState.ErrorCount);
        Assert.True(empty.Result.IsModelSet);
        Assert.Null(empty.Result.Model);
    }

    [Fact]
    public void TodoApiRoutes_TemplatesAllowInvalidIdsToReachValidation()
    {
        Assert.Equal("/api/todos/{id}", TodoApiRoutes.TodoByIdTemplate);
        Assert.Equal("/api/todos/{id}/completion", TodoApiRoutes.TodoCompletionTemplate);
        Assert.Equal("/api/todos/42", TodoApiRoutes.TodoById(42));
        Assert.Equal("/api/todos/42/completion", TodoApiRoutes.TodoCompletion(42));
    }

    private static async Task<DefaultModelBindingContext> BindQueryTimestampAsync(
        string propertyName,
        string? rawValue,
        bool includeParameter = true)
    {
        var values = includeParameter
            ? new Dictionary<string, StringValues> { [propertyName] = new StringValues(rawValue) }
            : new Dictionary<string, StringValues>();

        var context = new DefaultModelBindingContext
        {
            ModelMetadata = new EmptyModelMetadataProvider()
                .GetMetadataForProperty(typeof(TodoQueryParameters), propertyName),
            ModelName = propertyName,
            ModelState = new ModelStateDictionary(),
            ValueProvider = new QueryStringValueProvider(
                BindingSource.Query,
                new QueryCollection(values),
                CultureInfo.InvariantCulture)
        };

        var binder = new UtcDateTimeModelBinder();
        await binder.BindModelAsync(context);
        return context;
    }
}
