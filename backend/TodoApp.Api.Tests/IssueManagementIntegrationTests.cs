using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using TodoApp.Api.Contracts;
using TodoApp.Api.Entities;
using Xunit;

namespace TodoApp.Api.Tests;

/// <summary>
/// Integration tests for project-scoped issue lifecycle, key allocation, hierarchy,
/// assignment, optimistic concurrency, permissions, and personal Todo isolation.
/// </summary>
public sealed class IssueManagementIntegrationTests : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = TodoJsonOptions.CreateDefault();
    private readonly string _tempDirectory;

    public IssueManagementIntegrationTests()
    {
        _tempDirectory = Path.Combine(
            Path.GetTempPath(),
            $"todoapp-issue-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDirectory);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_tempDirectory))
        {
            try
            {
                Directory.Delete(_tempDirectory, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    [Fact]
    public async Task IssueLifecycle_KeysNeverReusedAfterArchive_AndHistoryRecorded()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var owner = await RegisterUserAsync(client, "owner@example.com", "Owner User");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.AccessToken);

        var project = await CreateProjectAsync(client, "Core Platform", "CORE");

        var epic = await CreateIssueAsync(client, project.Id, new CreateIssueRequest
        {
            Type = IssueType.Epic,
            Title = "Authentication Epic",
            Priority = IssuePriority.High
        });
        Assert.Equal("CORE-1", epic.Key);
        Assert.Equal(1, epic.IssueNumber);
        Assert.Equal(IssueStatus.ToDo, epic.Status);

        var story = await CreateIssueAsync(client, project.Id, new CreateIssueRequest
        {
            Type = IssueType.Story,
            Title = "Login Story",
            ParentIssueId = epic.Id,
            StoryPoints = 5
        });
        Assert.Equal("CORE-2", story.Key);
        Assert.Equal(epic.Id, story.ParentIssueId);
        Assert.Equal(epic.Key, story.ParentIssueKey);

        // Archive CORE-2
        var archiveResponse = await client.PostAsync($"/api/projects/{project.Id}/issues/{story.Id}/archive?version={story.Version}", null);
        Assert.Equal(HttpStatusCode.OK, archiveResponse.StatusCode);

        // Next created issue must be CORE-3, never reusing CORE-2
        var task = await CreateIssueAsync(client, project.Id, new CreateIssueRequest
        {
            Type = IssueType.Task,
            Title = "Setup CI",
            ParentIssueId = epic.Id
        });
        Assert.Equal("CORE-3", task.Key);

        // Verify history on archived issue
        var historyResponse = await client.GetAsync($"/api/projects/{project.Id}/issues/{story.Id}/history");
        Assert.Equal(HttpStatusCode.OK, historyResponse.StatusCode);
        var history = await historyResponse.Content.ReadFromJsonAsync<List<IssueHistoryDto>>(JsonOptions);
        Assert.NotNull(history);
        Assert.Contains(history!, h => h.Action == "Created");
        Assert.Contains(history!, h => h.Action == "Archived");

        // Personal Todos remain completely isolated
        var todosResponse = await client.GetAsync("/api/todos");
        Assert.Equal(HttpStatusCode.OK, todosResponse.StatusCode);
        var todosBody = await todosResponse.Content.ReadAsStringAsync();
        Assert.DoesNotContain("CORE-1", todosBody, StringComparison.Ordinal);
        Assert.DoesNotContain("Authentication Epic", todosBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task HierarchyValidation_RejectsInvalidParentsAndCrossProjectReferences()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var owner = await RegisterUserAsync(client, "owner2@example.com", "Owner Two");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.AccessToken);

        var projectA = await CreateProjectAsync(client, "Project A", "PROJA");
        var projectB = await CreateProjectAsync(client, "Project B", "PROJB");

        var epicA = await CreateIssueAsync(client, projectA.Id, new CreateIssueRequest
        {
            Type = IssueType.Epic,
            Title = "Epic A"
        });

        var epicB = await CreateIssueAsync(client, projectB.Id, new CreateIssueRequest
        {
            Type = IssueType.Epic,
            Title = "Epic B"
        });

        // Cross-project parent rejected
        var crossProjectResponse = await client.PostAsJsonAsync($"/api/projects/{projectA.Id}/issues", new CreateIssueRequest
        {
            Type = IssueType.Story,
            Title = "Cross Project Story",
            ParentIssueId = epicB.Id
        }, JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, crossProjectResponse.StatusCode);

        // Epic cannot have a parent
        var epicWithParentResponse = await client.PostAsJsonAsync($"/api/projects/{projectA.Id}/issues", new CreateIssueRequest
        {
            Type = IssueType.Epic,
            Title = "Nested Epic",
            ParentIssueId = epicA.Id
        }, JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, epicWithParentResponse.StatusCode);

        var storyA = await CreateIssueAsync(client, projectA.Id, new CreateIssueRequest
        {
            Type = IssueType.Story,
            Title = "Story A",
            ParentIssueId = epicA.Id
        });

        // Subtask cannot belong to Epic
        var subtaskUnderEpic = await client.PostAsJsonAsync($"/api/projects/{projectA.Id}/issues", new CreateIssueRequest
        {
            Type = IssueType.Subtask,
            Title = "Subtask under Epic",
            ParentIssueId = epicA.Id
        }, JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, subtaskUnderEpic.StatusCode);

        // Subtask can belong to Story
        var validSubtask = await CreateIssueAsync(client, projectA.Id, new CreateIssueRequest
        {
            Type = IssueType.Subtask,
            Title = "Valid Subtask",
            ParentIssueId = storyA.Id
        });
        Assert.Equal(storyA.Id, validSubtask.ParentIssueId);

        // Self-parenting rejected on update
        var selfParentResponse = await client.PutAsJsonAsync($"/api/projects/{projectA.Id}/issues/{storyA.Id}", new UpdateIssueRequest
        {
            Type = IssueType.Story,
            Title = "Story A",
            ParentIssueId = storyA.Id,
            Version = storyA.Version
        }, JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, selfParentResponse.StatusCode);
    }

    [Fact]
    public async Task AssignmentAndPermissions_EnforcedAndUnassignedOnMemberRemoval()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var owner = await RegisterUserAsync(client, "owner3@example.com", "Owner Three");
        var member = await RegisterUserAsync(client, "member3@example.com", "Member Three");
        var viewer = await RegisterUserAsync(client, "viewer3@example.com", "Viewer Three");
        var outsider = await RegisterUserAsync(client, "outsider3@example.com", "Outsider Three");

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.AccessToken);
        var project = await CreateProjectAsync(client, "Team Project", "TEAM");

        var addMemberResp = await client.PostAsJsonAsync($"/api/projects/{project.Id}/members", new AddProjectMemberRequest
        {
            Email = "member3@example.com",
            Role = ProjectRole.Member
        }, JsonOptions);
        Assert.Equal(HttpStatusCode.Created, addMemberResp.StatusCode);
        var addedMember = await addMemberResp.Content.ReadFromJsonAsync<ProjectMemberDto>(JsonOptions);
        Assert.NotNull(addedMember);

        var addViewerResp = await client.PostAsJsonAsync($"/api/projects/{project.Id}/members", new AddProjectMemberRequest
        {
            Email = "viewer3@example.com",
            Role = ProjectRole.Viewer
        }, JsonOptions);
        Assert.Equal(HttpStatusCode.Created, addViewerResp.StatusCode);

        // Assigning outsider fails
        var assignOutsiderResp = await client.PostAsJsonAsync($"/api/projects/{project.Id}/issues", new CreateIssueRequest
        {
            Type = IssueType.Bug,
            Title = "Invalid Assignee",
            AssigneeUserId = outsider.User.Id
        }, JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, assignOutsiderResp.StatusCode);

        // Assigning active member succeeds
        var bug = await CreateIssueAsync(client, project.Id, new CreateIssueRequest
        {
            Type = IssueType.Bug,
            Title = "Fix Login Bug",
            AssigneeUserId = member.User.Id
        });
        Assert.Equal(member.User.Id, bug.AssigneeUserId);

        // Viewer can read, but cannot create
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", viewer.AccessToken);
        var viewerRead = await client.GetAsync($"/api/projects/{project.Id}/issues/{bug.Id}");
        Assert.Equal(HttpStatusCode.OK, viewerRead.StatusCode);

        var viewerCreate = await client.PostAsJsonAsync($"/api/projects/{project.Id}/issues", new CreateIssueRequest
        {
            Type = IssueType.Task,
            Title = "Viewer Task"
        }, JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, viewerCreate.StatusCode);

        // Outsider gets 404
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", outsider.AccessToken);
        var outsiderRead = await client.GetAsync($"/api/projects/{project.Id}/issues/{bug.Id}");
        Assert.Equal(HttpStatusCode.NotFound, outsiderRead.StatusCode);

        // Owner removes member -> open issue is unassigned
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.AccessToken);
        var removeResp = await client.DeleteAsync($"/api/projects/{project.Id}/members/{addedMember!.Id}");
        Assert.Equal(HttpStatusCode.NoContent, removeResp.StatusCode);

        var updatedBug = await (await client.GetAsync($"/api/projects/{project.Id}/issues/{bug.Id}"))
            .Content.ReadFromJsonAsync<IssueDto>(JsonOptions);
        Assert.NotNull(updatedBug);
        Assert.Null(updatedBug!.AssigneeUserId);
    }

    [Fact]
    public async Task OptimisticConcurrency_StaleVersionReturnsConflict()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var owner = await RegisterUserAsync(client, "owner4@example.com", "Owner Four");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.AccessToken);

        var project = await CreateProjectAsync(client, "Concurrency Project", "CONC");
        var issue = await CreateIssueAsync(client, project.Id, new CreateIssueRequest
        {
            Type = IssueType.Task,
            Title = "Initial Title"
        });

        var firstUpdate = await client.PutAsJsonAsync($"/api/projects/{project.Id}/issues/{issue.Id}", new UpdateIssueRequest
        {
            Type = IssueType.Task,
            Title = "Updated Title",
            Status = IssueStatus.InProgress,
            Version = issue.Version
        }, JsonOptions);
        Assert.Equal(HttpStatusCode.OK, firstUpdate.StatusCode);

        var staleUpdate = await client.PutAsJsonAsync($"/api/projects/{project.Id}/issues/{issue.Id}", new UpdateIssueRequest
        {
            Type = IssueType.Task,
            Title = "Stale Title",
            Status = IssueStatus.Done,
            Version = issue.Version
        }, JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, staleUpdate.StatusCode);
    }

    private WebApplicationFactory<Program> CreateFactory()
    {
        var dbPath = Path.Combine(_tempDirectory, "todoapp-test.db");
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = $"Data Source={dbPath}",
                    ["Persistence:ApplyMigrationsOnStartup"] = "true",
                    ["Auth:JwtSigningKey"] = "integration-test-signing-key-with-at-least-32-chars",
                    ["Auth:Issuer"] = "TodoApp.Tests",
                    ["Auth:Audience"] = "TodoApp.Tests",
                    ["Auth:RateLimitPermitCount"] = "1000",
                    ["Auth:RateLimitWindowSeconds"] = "60"
                });
            });
        });
    }

    private static async Task<AuthSessionResponse> RegisterUserAsync(HttpClient client, string email, string _)
    {
        var response = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest
        {
            Email = email,
            Password = "Password123!"
        }, JsonOptions);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AuthSessionResponse>(JsonOptions))!;
    }

    private static async Task<ProjectDto> CreateProjectAsync(HttpClient client, string name, string key)
    {
        var response = await client.PostAsJsonAsync("/api/projects", new CreateProjectRequest
        {
            Name = name,
            Key = key
        }, JsonOptions);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ProjectDto>(JsonOptions))!;
    }

    private static async Task<IssueDto> CreateIssueAsync(HttpClient client, int projectId, CreateIssueRequest request)
    {
        var response = await client.PostAsJsonAsync($"/api/projects/{projectId}/issues", request, JsonOptions);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<IssueDto>(JsonOptions))!;
    }
}
