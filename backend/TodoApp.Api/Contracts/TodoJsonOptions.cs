using System.Text.Json;
using System.Text.Json.Serialization;

namespace TodoApp.Api.Contracts;

/// <summary>
/// Configures <see cref="JsonSerializerOptions"/> to enforce the TodoApp shared REST contract:
/// camelCase properties and dictionary keys, camelCase enum strings (no numeric enum values),
/// and strict ISO-8601 UTC <see cref="DateTime"/> serialization.
/// </summary>
public static class TodoJsonOptions
{
    public static JsonSerializerOptions Configure(JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.DictionaryKeyPolicy = JsonNamingPolicy.CamelCase;
        options.PropertyNameCaseInsensitive = true;

        if (!options.Converters.Any(converter => converter is JsonStringEnumConverter))
        {
            options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        }

        if (!options.Converters.Any(converter => converter is UtcDateTimeJsonConverter))
        {
            options.Converters.Add(new UtcDateTimeJsonConverter());
        }

        return options;
    }

    public static JsonSerializerOptions CreateDefault()
    {
        return Configure(new JsonSerializerOptions(JsonSerializerDefaults.Web));
    }
}

/// <summary>
/// Serializes all <see cref="DateTime"/> values as ISO-8601 UTC strings ending with <c>Z</c>,
/// and rejects timezone-naive timestamp strings on deserialization.
/// </summary>
public sealed class UtcDateTimeJsonConverter : JsonConverter<DateTime>
{
    private const string InvalidTimestampMessage =
        "Timestamp must be an ISO-8601 string with UTC 'Z' or an explicit timezone offset (e.g., '2026-12-20T18:30:00Z').";

    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException(InvalidTimestampMessage);
        }

        var raw = reader.GetString();
        if (!TodoDeadlineConventions.TryParseIso8601Utc(raw, out var utcValue))
        {
            throw new JsonException(InvalidTimestampMessage);
        }

        return utcValue;
    }

    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(TodoDeadlineConventions.FormatUtc(value));
    }
}
