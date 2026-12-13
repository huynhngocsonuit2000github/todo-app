using TodoApp.Api.Contracts;
using Xunit;

namespace TodoApp.Api.Tests.Contracts;

/// <summary>
/// Unit tests verifying UTC normalization, ISO-8601 parsing, deadline classification, and completion rate rules.
/// </summary>
public sealed class TodoDeadlineConventionsTests
{
    private static readonly DateTime ReferenceNowUtc = new(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void NormalizeToUtc_HandlesAllDateTimeKinds()
    {
        var utc = new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);
        var unspecified = new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Unspecified);
        var local = utc.ToLocalTime();

        Assert.Equal(utc, TodoDeadlineConventions.NormalizeToUtc(utc));
        Assert.Equal(DateTimeKind.Utc, TodoDeadlineConventions.NormalizeToUtc(unspecified).Kind);
        Assert.Equal(utc, TodoDeadlineConventions.NormalizeToUtc(unspecified));
        Assert.Equal(utc, TodoDeadlineConventions.NormalizeToUtc(local));
        Assert.Null(TodoDeadlineConventions.NormalizeToUtc((DateTime?)null));
    }

    [Theory]
    [InlineData("2026-12-20T18:30:00Z", 2026, 12, 20, 18, 30, 0)]
    [InlineData("2026-12-20T18:30:00.000z", 2026, 12, 20, 18, 30, 0)]
    [InlineData("2026-12-20T20:30:00+02:00", 2026, 12, 20, 18, 30, 0)]
    [InlineData("2026-12-20T13:30:00-05:00", 2026, 12, 20, 18, 30, 0)]
    public void TryParseIso8601Utc_AcceptsUtcAndExplicitOffsets(
        string raw,
        int year,
        int month,
        int day,
        int hour,
        int minute,
        int second)
    {
        var success = TodoDeadlineConventions.TryParseIso8601Utc(raw, out var parsedUtc);

        Assert.True(success);
        Assert.Equal(DateTimeKind.Utc, parsedUtc.Kind);
        Assert.Equal(new DateTime(year, month, day, hour, minute, second, DateTimeKind.Utc), parsedUtc);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("2026-12-20")]
    [InlineData("2026-12-20T18:30:00")]
    [InlineData("2026-02-30T18:30:00Z")]
    [InlineData("2026-12-20T18:30:00+25:00")]
    public void TryParseIso8601Utc_RejectsNaiveAndMalformedTimestamps(string? raw)
    {
        var success = TodoDeadlineConventions.TryParseIso8601Utc(raw, out _);

        Assert.False(success);
    }

    [Fact]
    public void ComputeDeadlineStatus_ClassifiesAllStatesAtUtcBoundaries()
    {
        var pastDeadline = ReferenceNowUtc.AddSeconds(-1);
        var exactNowDeadline = ReferenceNowUtc;
        var endOfTodayDeadline = new DateTime(2026, 12, 13, 23, 59, 59, DateTimeKind.Utc);
        var startOfTomorrowDeadline = new DateTime(2026, 12, 14, 0, 0, 0, DateTimeKind.Utc);

        Assert.Equal(
            TodoDeadlineStatus.None,
            TodoDeadlineConventions.ComputeDeadlineStatus(null, isCompleted: false, ReferenceNowUtc));
        Assert.Equal(
            TodoDeadlineStatus.None,
            TodoDeadlineConventions.ComputeDeadlineStatus(null, isCompleted: true, ReferenceNowUtc));

        Assert.Equal(
            TodoDeadlineStatus.Completed,
            TodoDeadlineConventions.ComputeDeadlineStatus(pastDeadline, isCompleted: true, ReferenceNowUtc));
        Assert.False(TodoDeadlineConventions.IsOverdue(pastDeadline, isCompleted: true, ReferenceNowUtc));

        Assert.Equal(
            TodoDeadlineStatus.Overdue,
            TodoDeadlineConventions.ComputeDeadlineStatus(pastDeadline, isCompleted: false, ReferenceNowUtc));
        Assert.True(TodoDeadlineConventions.IsOverdue(pastDeadline, isCompleted: false, ReferenceNowUtc));
        Assert.False(TodoDeadlineConventions.IsDueToday(pastDeadline, isCompleted: false, ReferenceNowUtc));

        Assert.Equal(
            TodoDeadlineStatus.DueToday,
            TodoDeadlineConventions.ComputeDeadlineStatus(exactNowDeadline, isCompleted: false, ReferenceNowUtc));
        Assert.True(TodoDeadlineConventions.IsDueToday(exactNowDeadline, isCompleted: false, ReferenceNowUtc));

        Assert.Equal(
            TodoDeadlineStatus.DueToday,
            TodoDeadlineConventions.ComputeDeadlineStatus(endOfTodayDeadline, isCompleted: false, ReferenceNowUtc));

        Assert.Equal(
            TodoDeadlineStatus.Upcoming,
            TodoDeadlineConventions.ComputeDeadlineStatus(startOfTomorrowDeadline, isCompleted: false, ReferenceNowUtc));
    }

    [Theory]
    [InlineData(0, 0, 0.0)]
    [InlineData(0, 5, 0.0)]
    [InlineData(1, 3, 33.33)]
    [InlineData(2, 3, 66.67)]
    [InlineData(5, 5, 100.0)]
    public void ComputeCompletionRate_ReturnsRoundedPercentage(int completed, int total, double expected)
    {
        Assert.Equal(expected, TodoDeadlineConventions.ComputeCompletionRate(completed, total));
    }

    [Fact]
    public void ComputeCompletionRate_ThrowsOnInvalidCounts()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TodoDeadlineConventions.ComputeCompletionRate(-1, 5));
        Assert.Throws<ArgumentOutOfRangeException>(() => TodoDeadlineConventions.ComputeCompletionRate(0, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => TodoDeadlineConventions.ComputeCompletionRate(6, 5));
    }
}
