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
/// Integration tests for backlog ordering, sprint planning, lifecycle transitions,
/// unfinished issue rollover, audit history, and project role authorization.
/// </summary>
public sealed class SprintBacklogIntegrationTests : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = TodoJsonOptions.CreateDefault();
    private readonly string _tempDirectory;

    public SprintBacklogIntegrationTests()
    {
        _tempDirectory = Path.Combine(
            Path.GetTempPath(),
            $"todoapp-sprint-tests-{Guid.NewGuid():N}");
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
    public async Task BacklogOrdering_AndMoveToSprint_PersistAcrossRefresh()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var owner = await RegisterUserAsync(client, "owner@example.com", "Owner User");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.AccessToken);

        var project = await CreateProjectAsync(client, "Core Platform", "CORE");
        var issue1 = await CreateIssueAsync(client, project.Id, new CreateIssueRequest { Title = "First issue" });
        var issue2 = await CreateIssueAsync(client, project.Id, new CreateIssueRequest { Title = "Second issue" });
        var issue3 = await CreateIssueAsync(client, project.Id, new CreateIssueRequest { Title = "Third issue" });

        // Reorder backlog: issue3, issue1, issue2
        var reorderResponse = await client.PutAsJsonAsync(
            $"/api/projects/{project.Id}/backlog/reorder",
            new ReorderIssuesRequest { OrderedIssueIds = new[] { issue3.Id, issue1.Id, issue2.Id } },
            JsonOptions);

        Assert.Equal(HttpStatusCode.OK, reorderResponse.StatusCode);

        var backlogResponse = await client.GetAsync($"/api/projects/{project.Id}/backlog");
        Assert.Equal(HttpStatusCode.OK, backlogResponse.StatusCode);

        var backlog = await backlogResponse.Content.ReadFromJsonAsync<BacklogResponseDto>(JsonOptions);
        Assert.NotNull(backlog);
        Assert.Equal(new[] { issue3.Id, issue1.Id, issue2.Id }, backlog!.BacklogIssues.Select(i => i.Id).ToArray());

        // Create sprint and move issue1 into it
        var sprint = await CreateSprintAsync(client, project.Id, new CreateSprintRequest { Name = "Sprint 1" });
        var moveResponse = await client.PutAsJsonAsync(
            $"/api/projects/{project.Id}/issues/{issue1.Id}/sprint",
            new MoveIssueToSprintRequest { SprintId = sprint.Id },
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, moveResponse.StatusCode);

        var refreshed = await client.GetFromJsonAsync<BacklogResponseDto>($"/api/projects/{project.Id}/backlog", JsonOptions);
        Assert.NotNull(refreshed);
        Assert.Equal(new[] { issue3.Id, issue2.Id }, refreshed!.BacklogIssues.Select(i => i.Id).ToArray());
        Assert.Single(refreshed.Sprints);
        Assert.Equal(new[] { issue1.Id }, refreshed.Sprints[0].Issues.Select(i => i.Id).ToArray());
    }

    [Fact]
    public async Task SprintLifecycle_EnforcesSingleActiveSprint_AndRollsOverUnfinishedIssues()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var owner = await RegisterUserAsync(client, "owner@example.com", "Owner User");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.AccessToken);

        var project = await CreateProjectAsync(client, "Core Platform", "CORE");

        // Invalid date range rejected
        var invalidSprintResponse = await client.PostAsJsonAsync(
            $"/api/projects/{project.Id}/sprints",
            new CreateSprintRequest
            {
                Name = "Invalid Dates",
                StartDateUtc = new DateTime(2026, 12, 20, 0, 0, 0, DateTimeKind.Utc),
                EndDateUtc = new DateTime(2026, 12, 19, 0, 0, 0, DateTimeKind.Utc)
            },
            JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, invalidSprintResponse.StatusCode);

        var sprint1 = await CreateSprintAsync(client, project.Id, new CreateSprintRequest { Name = "Sprint 1" });
        var sprint2 = await CreateSprintAsync(client, project.Id, new CreateSprintRequest { Name = "Sprint 2" });

        var doneIssue = await CreateIssueAsync(client, project.Id, new CreateIssueRequest
        {
            Title = "Completed work",
            Status = IssueStatus.Done
        });
        var unfinishedIssue = await CreateIssueAsync(client, project.Id, new CreateIssueRequest
        {
            Title = "Remaining work",
            Status = IssueStatus.InProgress
        });

        await client.PutAsJsonAsync(
            $"/api/projects/{project.Id}/issues/{doneIssue.Id}/sprint",
            new MoveIssueToSprintRequest { SprintId = sprint1.Id },
            JsonOptions);
        await client.PutAsJsonAsync(
            $"/api/projects/{project.Id}/issues/{unfinishedIssue.Id}/sprint",
            new MoveIssueToSprintRequest { SprintId = sprint1.Id },
            JsonOptions);

        // Start sprint 1
        var start1 = await client.PostAsJsonAsync(
            $"/api/projects/{project.Id}/sprints/{sprint1.Id}/start",
            new StartSprintRequest(),
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, start1.StatusCode);

        // Cannot start sprint 2 while sprint 1 is active
        var start2Conflict = await client.PostAsJsonAsync(
            $"/api/projects/{project.Id}/sprints/{sprint2.Id}/start",
            new StartSprintRequest(),
            JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, start2Conflict.StatusCode);

        // Complete sprint 1, moving unfinished issues to sprint 2
        var completeResponse = await client.PostAsJsonAsync(
            $"/api/projects/{project.Id}/sprints/{sprint1.Id}/complete",
            new CompleteSprintRequest { TargetSprintId = sprint2.Id },
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, completeResponse.StatusCode);

        var completedSprint1 = await completeResponse.Content.ReadFromJsonAsync<SprintDto>(JsonOptions);
        Assert.NotNull(completedSprint1);
        Assert.Equal(SprintStatus.Completed, completedSprint1!.Status);

        // Verify completed issue stayed in sprint 1, unfinished moved to sprint 2
        var sprint1Detail = await client.GetFromJsonAsync<SprintWithIssuesDto>(
            $"/api/projects/{project.Id}/sprints/{sprint1.Id}", JsonOptions);
        var sprint2Detail = await client.GetFromJsonAsync<SprintWithIssuesDto>(
            $"/api/projects/{project.Id}/sprints/{sprint2.Id}", JsonOptions);

        Assert.Equal(new[] { doneIssue.Id }, sprint1Detail!.Issues.Select(i => i.Id).ToArray());
        Assert.Equal(new[] { unfinishedIssue.Id }, sprint2Detail!.Issues.Select(i => i.Id).ToArray());

        // Verify audit history recorded SprintChanged
        var history = await client.GetFromJsonAsync<IReadOnlyList<IssueHistoryDto>>(
            $"/api/projects/{project.Id}/issues/{unfinishedIssue.Id}/history", JsonOptions);
        Assert.NotNull(history);
        Assert.Contains(history!, h => h.Action == "SprintChanged" && h.FieldName == "SprintId");
    }

    [Fact]
    public async Task SprintEndpoints_EnforceRoleAuthorization_AndProjectIsolation()
    {
        using var factory = CreateFactory();
        using var ownerClient = factory.CreateClient();
        using var memberClient = factory.CreateClient();
        using var outsiderClient = factory.CreateClient();

        var owner = await RegisterUserAsync(ownerClient, "owner@example.com", "Owner User");
        var member = await RegisterUserAsync(memberClient, "member@example.com", "Member User");
        var outsider = await RegisterUserAsync(outsiderClient, "outsider@example.com", "Outsider User");

        ownerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.AccessToken);
        memberClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", member.AccessToken);
        outsiderClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", outsider.AccessToken);

        var project = await CreateProjectAsync(ownerClient, "Core Platform", "CORE");

        await ownerClient.PostAsJsonAsync(
            $"/api/projects/{project.Id}/members",
            new AddProjectMemberRequest { Email = "member@example.com", Role = ProjectRole.Member },
            JsonOptions);

        // Member can read backlog, but cannot create sprint
        var memberRead = await memberClient.GetAsync($"/api/projects/{project.Id}/backlog");
        Assert.Equal(HttpStatusCode.OK, memberRead.StatusCode);

        var memberCreateSprint = await memberClient.PostAsJsonAsync(
            $"/api/projects/{project.Id}/sprints",
            new CreateSprintRequest { Name = "Unauthorized Sprint" },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, memberCreateSprint.StatusCode);

        // Outsider gets 404 NotFound
        var outsiderRead = await outsiderClient.GetAsync($"/api/projects/{project.Id}/backlog");
        Assert.Equal(HttpStatusCode.NotFound, outsiderRead.StatusCode);
    }

    private WebApplicationFactory<Program> CreateFactory()
    {
        var dbPath = Path.Combine(_tempDirectory, "todoapp-sprint-tests.db");
        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["ConnectionStrings:DefaultConnection"] = $"Data Source={dbPath}",
                        ["Auth:JwtSigningKey"] = "integration-test-signing-key-with-at-least-32-chars",
                        ["Auth:Issuer"] = "TodoApp.Tests",
                        ["Auth:Audience"] = "TodoApp.Tests",
                        ["Auth:RateLimitPermitCount"] = "1000",
                        ["Auth:RateLimitWindowSeconds"] = "60",
                        ["Persistence:ApplyMigrationsOnStartup"] = "true"
                    });
                });
            });
    }

    private static async Task<AuthSessionResponse> RegisterUserAsync(HttpClient client, string email, string displayName)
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

    private static async Task<SprintDto> CreateSprintAsync(HttpClient client, int projectId, CreateSprintRequest request)
    {
        var response = await client.PostAsJsonAsync($"/api/projects/{projectId}/sprints", request, JsonOptions);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<SprintDto>(JsonOptions))!;
    }
}
