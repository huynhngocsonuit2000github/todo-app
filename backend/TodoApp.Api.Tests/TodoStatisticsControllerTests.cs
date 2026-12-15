using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TodoApp.Api.Contracts;
using TodoApp.Api.Entities;
using TodoApp.Api.Persistence;
using Xunit;

namespace TodoApp.Api.Tests;

public sealed class TodoStatisticsControllerTests
{
    [Fact]
    public async Task GetStatistics_WhenEmpty_ReturnsZeroCounts()
    {
        using var factory = new StatisticsTestFactory(new FixedTimeProvider(new DateTimeOffset(2026, 12, 13, 10, 0, 0, TimeSpan.Zero)));
        using var client = await TestAuthHelper.CreateAuthenticatedClientAsync(factory);

        var response = await client.GetAsync(TodoApiRoutes.Statistics);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var stats = await response.Content.ReadFromJsonAsync<TodoStatisticsDto>();
        Assert.NotNull(stats);
        Assert.Equal(0, stats.TotalCount);
        Assert.Equal(0, stats.CompletedCount);
        Assert.Equal(0, stats.ActiveCount);
        Assert.Equal(0, stats.OverdueCount);
        Assert.Equal(0, stats.DueTodayCount);
        Assert.Equal(0, stats.UpcomingCount);
        Assert.Equal(0, stats.NoDeadlineCount);
        Assert.Equal(0.0, stats.CompletionRate);
        Assert.Equal(new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc), stats.ComputedAtUtc);
    }

    [Fact]
    public async Task GetStatistics_WithMixedTodos_ReturnsAccurateCounts()
    {
        var now = new DateTimeOffset(2026, 12, 13, 10, 0, 0, TimeSpan.Zero);
        using var factory = new StatisticsTestFactory(new FixedTimeProvider(now));
        using var session = await TestAuthHelper.CreateAuthenticatedSessionAsync(factory);

        await factory.SeedAsync(
            session.UserId,
            new Todo
            {
                Title = "Completed no deadline",
                IsCompleted = true,
                CreatedAt = now.UtcDateTime.AddDays(-2),
                Deadline = null
            },
            new Todo
            {
                Title = "Completed past deadline",
                IsCompleted = true,
                CreatedAt = now.UtcDateTime.AddDays(-2),
                Deadline = now.UtcDateTime.AddHours(-3)
            },
            new Todo
            {
                Title = "Active no deadline",
                IsCompleted = false,
                CreatedAt = now.UtcDateTime.AddDays(-1),
                Deadline = null
            },
            new Todo
            {
                Title = "Active overdue",
                IsCompleted = false,
                CreatedAt = now.UtcDateTime.AddDays(-1),
                Deadline = now.UtcDateTime.AddHours(-1)
            },
            new Todo
            {
                Title = "Active due today",
                IsCompleted = false,
                CreatedAt = now.UtcDateTime.AddHours(-2),
                Deadline = now.UtcDateTime.AddHours(4)
            },
            new Todo
            {
                Title = "Active upcoming",
                IsCompleted = false,
                CreatedAt = now.UtcDateTime.AddHours(-1),
                Deadline = now.UtcDateTime.AddDays(2)
            });

        var response = await session.Client.GetAsync(TodoApiRoutes.Statistics);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var stats = await response.Content.ReadFromJsonAsync<TodoStatisticsDto>();
        Assert.NotNull(stats);
        Assert.Equal(6, stats.TotalCount);
        Assert.Equal(2, stats.CompletedCount);
        Assert.Equal(4, stats.ActiveCount);
        Assert.Equal(1, stats.OverdueCount);
        Assert.Equal(1, stats.DueTodayCount);
        Assert.Equal(1, stats.UpcomingCount);
        Assert.Equal(2, stats.NoDeadlineCount);
        Assert.Equal(33.33, stats.CompletionRate);
    }

    private sealed class FixedTimeProvider : TimeProvider
    {
        private readonly DateTimeOffset _utcNow;

        public FixedTimeProvider(DateTimeOffset utcNow)
        {
            _utcNow = utcNow;
        }

        public override DateTimeOffset GetUtcNow() => _utcNow;
    }

    private sealed class StatisticsTestFactory : WebApplicationFactory<Program>
    {
        private readonly SqliteConnection _connection;
        private readonly TimeProvider _timeProvider;

        public StatisticsTestFactory(TimeProvider timeProvider)
        {
            _timeProvider = timeProvider;
            _connection = new SqliteConnection("DataSource=:memory:");
            _connection.Open();
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<TodoDbContext>>();
                services.RemoveAll<TodoDbContext>();
                services.AddDbContext<TodoDbContext>(options => options.UseSqlite(_connection));

                services.RemoveAll<TimeProvider>();
                services.AddSingleton(_timeProvider);
            });
        }

        public async Task SeedAsync(string userId, params Todo[] todos)
        {
            using var scope = Services.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<TodoDbContext>();
            foreach (var todo in todos)
            {
                todo.UserId = userId;
            }
            dbContext.Todos.AddRange(todos);
            await dbContext.SaveChangesAsync();
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                _connection.Dispose();
            }
        }
    }
}
