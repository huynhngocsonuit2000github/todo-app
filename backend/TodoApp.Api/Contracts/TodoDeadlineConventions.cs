using System.Globalization;
using System.Text.RegularExpressions;

namespace TodoApp.Api.Contracts;

/// <summary>
/// Deterministic deadline state derived from a Todo item's deadline, completion state, and current UTC time.
/// </summary>
public enum TodoDeadlineStatus
{
    None = 0,
    Completed = 1,
    Overdue = 2,
    DueToday = 3,
    Upcoming = 4
}

/// <summary>
/// Shared UTC timestamp normalization, ISO-8601 parsing, deadline classification, and statistics helpers.
/// </summary>
public static partial class TodoDeadlineConventions
{
    public const string InvalidTimestampMessage =
        "Timestamp must be an ISO-8601 string with UTC 'Z' or an explicit timezone offset (e.g., '2026-12-20T18:30:00Z').";

    [GeneratedRegex(
        @"^\d{4}-\d{2}-\d{2}[Tt]\d{2}:\d{2}:\d{2}(\.\d{1,7})?([Zz]|[+-]\d{2}:\d{2})$",
        RegexOptions.CultureInvariant)]
    private static partial Regex Iso8601WithTimezoneRegex();

    /// <summary>
    /// Normalizes a <see cref="DateTime"/> value to <see cref="DateTimeKind.Utc"/>.
    /// <see cref="DateTimeKind.Unspecified"/> values (such as SQLite reads) are treated as UTC.
    /// </summary>
    public static DateTime NormalizeToUtc(DateTime value)
    {
        return value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };
    }

    /// <summary>
    /// Normalizes a nullable <see cref="DateTime"/> value to <see cref="DateTimeKind.Utc"/>.
    /// </summary>
    public static DateTime? NormalizeToUtc(DateTime? value)
    {
        return value.HasValue ? NormalizeToUtc(value.Value) : null;
    }

    /// <summary>
    /// Parses an ISO-8601 timestamp string that explicitly includes <c>Z</c> or a UTC offset (<c>±HH:MM</c>)
    /// and converts it to <see cref="DateTimeKind.Utc"/>. Rejects timezone-naive strings.
    /// </summary>
    public static bool TryParseIso8601Utc(string? raw, out DateTime utcValue)
    {
        utcValue = default;

        if (string.IsNullOrWhiteSpace(raw) || !Iso8601WithTimezoneRegex().IsMatch(raw))
        {
            return false;
        }

        if (!DateTimeOffset.TryParse(
                raw,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var parsed))
        {
            return false;
        }

        utcValue = parsed.UtcDateTime;
        return true;
    }

    /// <summary>
    /// Formats a <see cref="DateTime"/> as a canonical ISO-8601 round-trip UTC string ending with <c>Z</c>.
    /// </summary>
    public static string FormatUtc(DateTime value)
    {
        return NormalizeToUtc(value).ToString("O", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Classifies a Todo item's deadline relative to <paramref name="nowUtc"/>.
    /// Completed items with a deadline are classified as <see cref="TodoDeadlineStatus.Completed"/> and are never overdue.
    /// </summary>
    public static TodoDeadlineStatus ComputeDeadlineStatus(
        DateTime? deadline,
        bool isCompleted,
        DateTime nowUtc)
    {
        if (!deadline.HasValue)
        {
            return TodoDeadlineStatus.None;
        }

        if (isCompleted)
        {
            return TodoDeadlineStatus.Completed;
        }

        var normalizedDeadline = NormalizeToUtc(deadline.Value);
        var normalizedNow = NormalizeToUtc(nowUtc);

        if (normalizedDeadline < normalizedNow)
        {
            return TodoDeadlineStatus.Overdue;
        }

        var startOfNextUtcDay = new DateTime(
            normalizedNow.Year,
            normalizedNow.Month,
            normalizedNow.Day,
            0,
            0,
            0,
            DateTimeKind.Utc).AddDays(1);

        return normalizedDeadline < startOfNextUtcDay
            ? TodoDeadlineStatus.DueToday
            : TodoDeadlineStatus.Upcoming;
    }

    /// <summary>
    /// Returns <see langword="true"/> when the Todo is active and its UTC deadline is strictly earlier than <paramref name="nowUtc"/>.
    /// </summary>
    public static bool IsOverdue(DateTime? deadline, bool isCompleted, DateTime nowUtc)
    {
        return ComputeDeadlineStatus(deadline, isCompleted, nowUtc) == TodoDeadlineStatus.Overdue;
    }

    /// <summary>
    /// Returns <see langword="true"/> when the Todo is active and its UTC deadline falls later on the same UTC calendar day as <paramref name="nowUtc"/>.
    /// </summary>
    public static bool IsDueToday(DateTime? deadline, bool isCompleted, DateTime nowUtc)
    {
        return ComputeDeadlineStatus(deadline, isCompleted, nowUtc) == TodoDeadlineStatus.DueToday;
    }

    /// <summary>
    /// Computes completion percentage (<c>0</c> to <c>100</c>) rounded to 2 decimal places away from zero.
    /// </summary>
    public static double ComputeCompletionRate(int completedCount, int totalCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(completedCount);
        ArgumentOutOfRangeException.ThrowIfNegative(totalCount);

        if (completedCount > totalCount)
        {
            throw new ArgumentOutOfRangeException(
                nameof(completedCount),
                completedCount,
                "Completed count cannot exceed total count.");
        }

        if (totalCount == 0)
        {
            return 0.0;
        }

        return Math.Round((double)completedCount / totalCount * 100.0, 2, MidpointRounding.AwayFromZero);
    }
}
