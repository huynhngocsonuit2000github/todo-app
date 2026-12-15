using Microsoft.EntityFrameworkCore;
using TodoApp.Api.Contracts;
using TodoApp.Api.Persistence;

namespace TodoApp.Api.Services;

/// <summary>
/// Entity Framework Core implementation of <see cref="ITodoStatisticsService"/>.
/// </summary>
public sealed class TodoStatisticsService : ITodoStatisticsService
{
    private readonly TodoDbContext _dbContext;
    private readonly TimeProvider _timeProvider;

    public TodoStatisticsService(TodoDbContext dbContext, TimeProvider timeProvider)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    /// <inheritdoc />
    public async Task<TodoStatisticsDto> GetStatisticsAsync(string userId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;

        var items = await _dbContext.Todos
            .AsNoTracking()
            .Where(todo => todo.UserId == userId)
            .Select(todo => new { todo.IsCompleted, todo.Deadline })
            .ToListAsync(cancellationToken);

        var totalCount = items.Count;
        var completedCount = 0;
        var overdueCount = 0;
        var dueTodayCount = 0;
        var upcomingCount = 0;
        var noDeadlineCount = 0;

        foreach (var item in items)
        {
            if (item.IsCompleted)
            {
                completedCount++;
            }

            switch (TodoDeadlineConventions.ComputeDeadlineStatus(item.Deadline, item.IsCompleted, nowUtc))
            {
                case TodoDeadlineStatus.None:
                    noDeadlineCount++;
                    break;
                case TodoDeadlineStatus.Overdue:
                    overdueCount++;
                    break;
                case TodoDeadlineStatus.DueToday:
                    dueTodayCount++;
                    break;
                case TodoDeadlineStatus.Upcoming:
                    upcomingCount++;
                    break;
            }
        }

        var activeCount = totalCount - completedCount;
        var completionRate = TodoDeadlineConventions.ComputeCompletionRate(completedCount, totalCount);

        return new TodoStatisticsDto(
            TotalCount: totalCount,
            CompletedCount: completedCount,
            ActiveCount: activeCount,
            OverdueCount: overdueCount,
            DueTodayCount: dueTodayCount,
            UpcomingCount: upcomingCount,
            NoDeadlineCount: noDeadlineCount,
            CompletionRate: completionRate,
            ComputedAtUtc: nowUtc);
    }
}
