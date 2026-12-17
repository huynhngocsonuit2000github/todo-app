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
/// Integration tests for project/sprint Kanban board queries, status mutations,
/// optimistic concurrency, IssueHistory audit entries, and role-based authorization.
/// </summary>
public sealed class ProjectBoardIntegrationTests : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = TodoJsonOptions.CreateDefault();
    private readonly string _tempDirectory;

    public ProjectBoardIntegrationTests()
    {
        _tempDirectory = Path.Combine(
            Path.GetTempPath(),
            $"todoapp-board-tests-{Guid.NewGuid():N}");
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
    public async Task GetBoard_SupportsProjectAndSprintScopingAndFilters()
    {
        using var factory = CreateFactory();
        using var ownerClient = factory.CreateClient();
        var owner = await RegisterAndAuthorizeAsync(ownerClient, "board-owner@example.com", "Board Owner");

        var project = await CreateProjectAsync(ownerClient, "Board Project", "BRD");
        var sprint = await CreateSprintAsync(ownerClient, project.Id, "Sprint 1");

        var todoIssue = await CreateIssueAsync(ownerClient, project.Id, new CreateIssueRequest
        {
            Type = IssueType.Task,
            Title = "Board ToDo Task",
            Priority = IssuePriority.High,
            AssigneeUserId = owner.Id
        });

        var sprintBug = await CreateIssueAsync(ownerClient, project.Id, new CreateIssueRequest
        {
            Type = IssueType.Bug,
            Title = "Sprint InProgress Bug",
            Priority = IssuePriority.Critical,
            Status = IssueStatus.InProgress
        });

        var moveSprintResponse = await ownerClient.PutAsJsonAsync(
            $"/api/projects/{project.Id}/issues/{sprintBug.Id}/sprint",
            new MoveIssueToSprintRequest { SprintId = sprint.Id });
        Assert.Equal(HttpStatusCode.OK, moveSprintResponse.StatusCode);

        // Project-wide board
        var projectBoardResponse = await ownerClient.GetAsync($"/api/projects/{project.Id}/board");
        Assert.Equal(HttpStatusCode.OK, projectBoardResponse.StatusCode);
        var projectBoard = await projectBoardResponse.Content.ReadFromJsonAsync<ProjectBoardDto>(JsonOptions);
        Assert.NotNull(projectBoard);
        Assert.Null(projectBoard!.SprintId);
        Assert.Single(projectBoard.ToDo);
        Assert.Single(projectBoard.InProgress);
        Assert.Empty(projectBoard.Done);

        // Sprint-scoped board
        var sprintBoardResponse = await ownerClient.GetAsync($"/api/projects/{project.Id}/board?sprintId={sprint.Id}");
        Assert.Equal(HttpStatusCode.OK, sprintBoardResponse.StatusCode);
        var sprintBoard = await sprintBoardResponse.Content.ReadFromJsonAsync<ProjectBoardDto>(JsonOptions);
        Assert.NotNull(sprintBoard);
        Assert.Equal(sprint.Id, sprintBoard!.SprintId);
        Assert.Equal("Sprint 1", sprintBoard.SprintName);
        Assert.Empty(sprintBoard.ToDo);
        Assert.Single(sprintBoard.InProgress);
        Assert.Equal(sprintBug.Id, sprintBoard.InProgress[0].Id);

        // Filter by assignee, type, priority
        var filteredResponse = await ownerClient.GetAsync(
            $"/api/projects/{project.Id}/board?assigneeUserId={Uri.EscapeDataString(owner.Id)}&type=Task&priority=High");
        Assert.Equal(HttpStatusCode.OK, filteredResponse.StatusCode);
        var filteredBoard = await filteredResponse.Content.ReadFromJsonAsync<ProjectBoardDto>(JsonOptions);
        Assert.NotNull(filteredBoard);
        Assert.Single(filteredBoard!.ToDo);
        Assert.Equal(todoIssue.Id, filteredBoard.ToDo[0].Id);
        Assert.Empty(filteredBoard.InProgress);
    }

    [Fact]
    public async Task UpdateIssueStatus_PersistsStatusRecordsHistoryAndEnforcesConcurrency()
    {
        using var factory = CreateFactory();
        using var ownerClient = factory.CreateClient();
        await RegisterAndAuthorizeAsync(ownerClient, "status-owner@example.com", "Status Owner");

        var project = await CreateProjectAsync(ownerClient, "Status Project", "STS");
        var issue = await CreateIssueAsync(ownerClient, project.Id, new CreateIssueRequest
        {
            Type = IssueType.Task,
            Title = "Move me on board"
        });

        // Move ToDo -> InProgress
        var patchResponse = await ownerClient.PatchAsJsonAsync(
            $"/api/projects/{project.Id}/issues/{issue.Id}/status",
            new UpdateIssueStatusRequest
            {
                Status = IssueStatus.InProgress,
                Version = issue.Version
            },
            JsonOptions);

        Assert.Equal(HttpStatusCode.OK, patchResponse.StatusCode);
        var updated = await patchResponse.Content.ReadFromJsonAsync<IssueDto>(JsonOptions);
        Assert.NotNull(updated);
        Assert.Equal(IssueStatus.InProgress, updated!.Status);
        Assert.Equal(issue.Version + 1, updated.Version);

        // Stale version fails with 409 Conflict
        var staleResponse = await ownerClient.PatchAsJsonAsync(
            $"/api/projects/{project.Id}/issues/{issue.Id}/status",
            new UpdateIssueStatusRequest
            {
                Status = IssueStatus.Done,
                Version = issue.Version
            },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, staleResponse.StatusCode);

        // History records Status change
        var historyResponse = await ownerClient.GetAsync($"/api/projects/{project.Id}/issues/{issue.Id}/history");
        Assert.Equal(HttpStatusCode.OK, historyResponse.StatusCode);
        var history = await historyResponse.Content.ReadFromJsonAsync<List<IssueHistoryDto>>(JsonOptions);
        Assert.NotNull(history);
        Assert.Contains(history!, h =>
            h.FieldName == "Status" &&
            h.OldValue == nameof(IssueStatus.ToDo) &&
            h.NewValue == nameof(IssueStatus.InProgress));
    }

    [Fact]
    public async Task BoardAndStatusUpdate_EnforceViewerAndNonMemberPermissions()
    {
        using var factory = CreateFactory();
        using var ownerClient = factory.CreateClient();
        using var viewerClient = factory.CreateClient();
        using var outsiderClient = factory.CreateClient();

        await RegisterAndAuthorizeAsync(ownerClient, "perm-owner@example.com", "Perm Owner");
        var viewer = await RegisterAndAuthorizeAsync(viewerClient, "perm-viewer@example.com", "Perm Viewer");
        await RegisterAndAuthorizeAsync(outsiderClient, "perm-outsider@example.com", "Perm Outsider");

        var project = await CreateProjectAsync(ownerClient, "Perm Project", "PRM");
        var addViewerResponse = await ownerClient.PostAsJsonAsync(
            $"/api/projects/{project.Id}/members",
            new AddProjectMemberRequest { Email = viewer.Email, Role = ProjectRole.Viewer },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, addViewerResponse.StatusCode);

        var issue = await CreateIssueAsync(ownerClient, project.Id, new CreateIssueRequest
        {
            Type = IssueType.Task,
            Title = "Protected Task"
        });

        // Viewer can read board
        var viewerBoardResponse = await viewerClient.GetAsync($"/api/projects/{project.Id}/board");
        Assert.Equal(HttpStatusCode.OK, viewerBoardResponse.StatusCode);

        // Viewer cannot mutate status
        var viewerPatchResponse = await viewerClient.PatchAsJsonAsync(
            $"/api/projects/{project.Id}/issues/{issue.Id}/status",
            new UpdateIssueStatusRequest { Status = IssueStatus.Done, Version = issue.Version },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, viewerPatchResponse.StatusCode);

        // Non-member cannot read board or mutate status
        var outsiderBoardResponse = await outsiderClient.GetAsync($"/api/projects/{project.Id}/board");
        Assert.Equal(HttpStatusCode.NotFound, outsiderBoardResponse.StatusCode);

        var outsiderPatchResponse = await outsiderClient.PatchAsJsonAsync(
            $"/api/projects/{project.Id}/issues/{issue.Id}/status",
            new UpdateIssueStatusRequest { Status = IssueStatus.Done, Version = issue.Version },
            JsonOptions);
        Assert.Equal(HttpStatusCode.NotFound, outsiderPatchResponse.StatusCode);
    }

    private WebApplicationFactory<Program> CreateFactory()
    {
        var dbPath = Path.Combine(_tempDirectory, "todoapp-board-tests.db");
        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Development");
                builder.ConfigureAppConfiguration((_, configBuilder) =>
                {
                    configBuilder.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["ConnectionStrings:DefaultConnection"] = $"Data Source={dbPath}",
                        ["Persistence:ApplyMigrationsAtStartup"] = "true"
                    });
                });
            });
    }

    private static async Task<AuthUserDto> RegisterAndAuthorizeAsync(
        HttpClient client,
        string email,
        string displayName)
    {
        var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest
            {
                Email = email,
                Password = "Password123!"
            });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var auth = await response.Content.ReadFromJsonAsync<AuthSessionResponse>(JsonOptions);
        Assert.NotNull(auth);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
        return auth.User;
    }

    private static async Task<ProjectDto> CreateProjectAsync(HttpClient client, string name, string key)
    {
        var response = await client.PostAsJsonAsync(
            "/api/projects",
            new CreateProjectRequest { Name = name, Key = key });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ProjectDto>(JsonOptions))!;
    }

    private static async Task<SprintDto> CreateSprintAsync(HttpClient client, int projectId, string name)
    {
        var response = await client.PostAsJsonAsync(
            $"/api/projects/{projectId}/sprints",
            new CreateSprintRequest { Name = name });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<SprintDto>(JsonOptions))!;
    }

    private static async Task<IssueDto> CreateIssueAsync(HttpClient client, int projectId, CreateIssueRequest request)
    {
        var response = await client.PostAsJsonAsync(
            $"/api/projects/{projectId}/issues",
            request,
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<IssueDto>(JsonOptions))!;
    }
}
