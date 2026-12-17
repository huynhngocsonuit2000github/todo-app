using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using TodoApp.Api.Entities;

namespace TodoApp.Api.Persistence;

/// <summary>
/// Entity Framework Core database context for TodoApp persistence and ASP.NET Core Identity.
/// </summary>
public class TodoDbContext : IdentityDbContext<ApplicationUser>
{
    public TodoDbContext(DbContextOptions<TodoDbContext> options)
        : base(options)
    {
    }

    public DbSet<Todo> Todos => Set<Todo>();

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<Tag> Tags => Set<Tag>();

    public DbSet<TodoTag> TodoTags => Set<TodoTag>();

    public DbSet<Subtask> Subtasks => Set<Subtask>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<Project> Projects => Set<Project>();

    public DbSet<ProjectMember> ProjectMembers => Set<ProjectMember>();

    public DbSet<Issue> Issues => Set<Issue>();

    public DbSet<IssueHistory> IssueHistory => Set<IssueHistory>();

    public DbSet<IssueLink> IssueLinks => Set<IssueLink>();

    public DbSet<IssueComment> IssueComments => Set<IssueComment>();

    public DbSet<Sprint> Sprints => Set<Sprint>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(TodoDbContext).Assembly);
    }
}
