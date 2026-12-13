using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace TodoApp.Api.Contracts;

/// <summary>
/// ASP.NET Core model binder for query or route <see cref="DateTime"/> parameters that enforces
/// ISO-8601 timestamps with <c>Z</c> or an explicit <c>±HH:MM</c> offset and normalizes them to UTC.
/// </summary>
public sealed class UtcDateTimeModelBinder : IModelBinder
{
    public Task BindModelAsync(ModelBindingContext bindingContext)
    {
        ArgumentNullException.ThrowIfNull(bindingContext);

        var modelName = bindingContext.ModelName;
        var valueProviderResult = bindingContext.ValueProvider.GetValue(modelName);
        if (valueProviderResult == ValueProviderResult.None)
        {
            return Task.CompletedTask;
        }

        bindingContext.ModelState.SetModelValue(modelName, valueProviderResult);

        var rawValue = valueProviderResult.FirstValue;
        if (string.IsNullOrEmpty(rawValue))
        {
            if (bindingContext.ModelMetadata.IsReferenceOrNullableType)
            {
                bindingContext.Result = ModelBindingResult.Success(null);
            }
            else
            {
                bindingContext.ModelState.TryAddModelError(
                    modelName,
                    TodoDeadlineConventions.InvalidTimestampMessage);
            }

            return Task.CompletedTask;
        }

        if (!TodoDeadlineConventions.TryParseIso8601Utc(rawValue, out var utcValue))
        {
            bindingContext.ModelState.TryAddModelError(
                modelName,
                TodoDeadlineConventions.InvalidTimestampMessage);
            return Task.CompletedTask;
        }

        bindingContext.Result = ModelBindingResult.Success(utcValue);
        return Task.CompletedTask;
    }
}
