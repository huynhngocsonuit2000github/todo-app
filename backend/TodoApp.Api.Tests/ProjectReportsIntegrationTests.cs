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
/// Integration tests for project dashboard overview, sprint progress (including historical sprint scope),
/// member workload, empty project edge cases, personal Todo isolation, and project RBAC/membership enforcement.
/// </summary>
public sealed class ProjectReportsIntegrationTests : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = TodoJsonOptions.CreateDefault();
    private readonly string _tempDirectory;

    public ProjectReportsIntegrationTests()
    {
        _tempDirectory = Path.Combine(
            Path.GetTempPath(),
            $"todoapp-reports-tests-{Guid.NewGuid():N}");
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
    public async Task GetDashboard_EmptyProject_ReturnsZeroMetricsWithoutDivisionByZero()
    {
        using var factory = CreateFactory();
        using var ownerClient = factory.CreateClient();

        var owner = await RegisterAndAuthorizeAsync(ownerClient, "empty-owner@example.com");
        var project = await CreateProjectAsync(ownerClient, "Empty Workspace", "EMP");

        var response = await ownerClient.GetAsync($"/api/projects/{project.Id}/reports/dashboard");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var report = await response.Content.ReadFromJsonAsync<ProjectDashboardReportDto>(JsonOptions);
        Assert.NotNull(report);
        Assert.Equal(project.Id, report!.ProjectId);
        Assert.Equal("EMP", report.ProjectKey);
        Assert.Equal(ProjectRole.Owner, report.CurrentUserRole);
        Assert.Null(report.ActiveSprintId);
        Assert.Null(report.SelectedSprint);
        Assert.Empty(report.Sprints);

        Assert.Equal(0, report.ProjectProgress.TotalIssueCount);
        Assert.Equal(0, report.ProjectProgress.OpenIssueCount);
        Assert.Equal(0, report.ProjectProgress.CompletedIssueCount);
        Assert.Equal(0, report.ProjectProgress.ArchivedIssueCount);
        Assert.Equal(0.0, report.ProjectProgress.CompletionRate);
        Assert.Equal(0, report.ProjectProgress.TotalStoryPoints);
        Assert.Equal(0.0, report.ProjectProgress.StoryPointCompletionRate);
        Assert.Equal(0, report.ProjectProgress.EstimatedIssueCount);
        Assert.Equal(0, report.ProjectProgress.UnestimatedIssueCount);

        Assert.Equal(0, report.Workload.TotalOpenIssueCount);
        Assert.Equal(0, report.Workload.TotalOpenStoryPoints);
        var ownerWorkload = Assert.Single(report.Workload.Members);
        Assert.Equal(owner.Id, ownerWorkload.UserId);
        Assert.Equal(0, ownerWorkload.OpenIssueCount);
        Assert.Equal(0.0, ownerWorkload.OpenIssueShareRate);
        Assert.Equal(0.0, ownerWorkload.OpenStoryPointShareRate);
        Assert.Equal(0, report.Workload.Unassigned.OpenIssueCount);
        Assert.Equal(0.0, report.Workload.Unassigned.OpenIssueShareRate);
    }

    [Fact]
    public async Task GetDashboard_ComputesProgressWorkloadExcludesArchivedAndPersonalTodosAndReflectsBoardUpdates()
    {
        using var factory = CreateFactory();
        using var ownerClient = factory.CreateClient();
        using var memberClient = factory.CreateClient();

        var owner = await RegisterAndAuthorizeAsync(ownerClient, "metrics-owner@example.com");
        var member = await RegisterAndAuthorizeAsync(memberClient, "metrics-member@example.com");

        // Personal todos must never leak into project reports.
        var todoResponse = await ownerClient.PostAsJsonAsync(
            "/api/todos",
            new CreateTodoRequest { Title = "Private personal todo", Priority = TodoPriority.High },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, todoResponse.StatusCode);

        var projectA = await CreateProjectAsync(ownerClient, "Alpha Platform", "ALP");
        var projectB = await CreateProjectAsync(ownerClient, "Beta Platform", "BET");

        await AddMemberAsync(ownerClient, projectA.Id, member.Email, ProjectRole.Member);

        // Cross-project noise in Project B must never appear in Project A aggregates.
        await CreateIssueAsync(ownerClient, projectB.Id, new CreateIssueRequest
        {
            Type = IssueType.Bug,
            Title = "Beta issue",
            Status = IssueStatus.InProgress,
            StoryPoints = 13,
            AssigneeUserId = owner.Id
        });

        var sprint1 = await CreateSprintAsync(ownerClient, projectA.Id, "Sprint 1");
        await StartSprintAsync(ownerClient, projectA.Id, sprint1.Id);

        // 1. Done issue assigned to owner, 5 pts, in Sprint 1
        var doneIssue = await CreateIssueAsync(ownerClient, projectA.Id, new CreateIssueRequest
        {
            Type = IssueType.Story,
            Title = "Completed story",
            Status = IssueStatus.Done,
            StoryPoints = 5,
            AssigneeUserId = owner.Id
        });
        await MoveIssueToSprintAsync(ownerClient, projectA.Id, doneIssue.Id, sprint1.Id);

        // 2. InProgress issue assigned to member, 3 pts, in Sprint 1
        var inProgressIssue = await CreateIssueAsync(ownerClient, projectA.Id, new CreateIssueRequest
        {
            Type = IssueType.Task,
            Title = "Active sprint task",
            Status = IssueStatus.InProgress,
            StoryPoints = 3,
            AssigneeUserId = member.Id
        });
        await MoveIssueToSprintAsync(ownerClient, projectA.Id, inProgressIssue.Id, sprint1.Id);

        // 3. Unassigned ToDo issue without story points in backlog
        await CreateIssueAsync(ownerClient, projectA.Id, new CreateIssueRequest
        {
            Type = IssueType.Bug,
            Title = "Unassigned bug without estimate",
            Status = IssueStatus.ToDo,
            StoryPoints = null,
            AssigneeUserId = null
        });

        // 4. Open issue assigned to member without story points in Sprint 1
        var memberUnestimated = await CreateIssueAsync(ownerClient, projectA.Id, new CreateIssueRequest
        {
            Type = IssueType.Task,
            Title = "Member unestimated task",
            Status = IssueStatus.ToDo,
            StoryPoints = null,
            AssigneeUserId = member.Id
        });
        await MoveIssueToSprintAsync(ownerClient, projectA.Id, memberUnestimated.Id, sprint1.Id);

        // 5. Archived open issue (must be excluded from active metrics & active workload)
        var archivedIssue = await CreateIssueAsync(ownerClient, projectA.Id, new CreateIssueRequest
        {
            Type = IssueType.Task,
            Title = "Archived noise",
            Status = IssueStatus.ToDo,
            StoryPoints = 20,
            AssigneeUserId = owner.Id
        });
        var archiveResponse = await ownerClient.PostAsync(
            $"/api/projects/{projectA.Id}/issues/{archivedIssue.Id}/archive",
            null);
        Assert.Equal(HttpStatusCode.OK, archiveResponse.StatusCode);

        // Query Project A dashboard
        var dashboard = await ownerClient.GetFromJsonAsync<ProjectDashboardReportDto>(
            $"/api/projects/{projectA.Id}/reports/dashboard",
            JsonOptions);
        Assert.NotNull(dashboard);

        // Project-level progress: 4 active issues (1 Done, 1 InProgress, 2 ToDo), 1 archived excluded
        var progress = dashboard!.ProjectProgress;
        Assert.Equal(4, progress.TotalIssueCount);
        Assert.Equal(2, progress.ToDoCount);
        Assert.Equal(1, progress.InProgressCount);
        Assert.Equal(1, progress.DoneCount);
        Assert.Equal(3, progress.OpenIssueCount);
        Assert.Equal(1, progress.CompletedIssueCount);
        Assert.Equal(1, progress.ArchivedIssueCount);
        Assert.Equal(1, progress.BacklogIssueCount);
        Assert.Equal(1, progress.UnassignedIssueCount);
        Assert.Equal(25.0, progress.CompletionRate);

        // Story-point metrics distinct from issue count metrics: 5 done / 8 total = 62.5%
        Assert.Equal(8, progress.TotalStoryPoints);
        Assert.Equal(5, progress.CompletedStoryPoints);
        Assert.Equal(3, progress.RemainingStoryPoints);
        Assert.Equal(62.5, progress.StoryPointCompletionRate);
        Assert.Equal(2, progress.EstimatedIssueCount);
        Assert.Equal(2, progress.UnestimatedIssueCount);

        // Active Sprint 1 progress: 3 issues (1 Done, 1 InProgress, 1 ToDo)
        Assert.Equal(sprint1.Id, dashboard.ActiveSprintId);
        var sprintReport = Assert.Single(dashboard.Sprints);
        Assert.False(sprintReport.IsHistoricalScope);
        Assert.Equal(3, sprintReport.TotalIssueCount);
        Assert.Equal(1, sprintReport.ToDoCount);
        Assert.Equal(1, sprintReport.InProgressCount);
        Assert.Equal(1, sprintReport.DoneCount);
        Assert.Equal(33.33, sprintReport.CompletionRate);
        Assert.Equal(8, sprintReport.TotalStoryPoints);
        Assert.Equal(5, sprintReport.CompletedStoryPoints);
        Assert.Equal(62.5, sprintReport.StoryPointCompletionRate);
        Assert.Equal(2, sprintReport.EstimatedIssueCount);
        Assert.Equal(1, sprintReport.UnestimatedIssueCount);

        // Workload: 3 open issues total (Member: 2 open, 3 pts, 1 unestimated; Owner: 0 open, 1 done; Unassigned: 1 open, 0 pts, 1 unestimated)
        var workload = dashboard.Workload;
        Assert.Equal(3, workload.TotalOpenIssueCount);
        Assert.Equal(3, workload.TotalOpenStoryPoints);
        Assert.Equal(1, workload.TotalEstimatedOpenIssueCount);
        Assert.Equal(2, workload.TotalUnestimatedOpenIssueCount);

        var memberRow = workload.Members.Single(m => m.UserId == member.Id);
        Assert.Equal(2, memberRow.OpenIssueCount);
        Assert.Equal(1, memberRow.ToDoCount);
        Assert.Equal(1, memberRow.InProgressCount);
        Assert.Equal(0, memberRow.DoneIssueCount);
        Assert.Equal(3, memberRow.OpenStoryPoints);
        Assert.Equal(1, memberRow.EstimatedOpenIssueCount);
        Assert.Equal(1, memberRow.UnestimatedOpenIssueCount);
        Assert.Equal(66.67, memberRow.OpenIssueShareRate);
        Assert.Equal(100.0, memberRow.OpenStoryPointShareRate);

        var ownerRow = workload.Members.Single(m => m.UserId == owner.Id);
        Assert.Equal(0, ownerRow.OpenIssueCount);
        Assert.Equal(1, ownerRow.DoneIssueCount);
        Assert.Equal(0, ownerRow.OpenStoryPoints);

        Assert.Equal(1, workload.Unassigned.OpenIssueCount);
        Assert.Equal(1, workload.Unassigned.ToDoCount);
        Assert.Equal(0, workload.Unassigned.OpenStoryPoints);
        Assert.Equal(1, workload.Unassigned.UnestimatedOpenIssueCount);
        Assert.Equal(33.33, workload.Unassigned.OpenIssueShareRate);

        // Move inProgressIssue to Done via Kanban board endpoint and verify reports update immediately.
        var patchResponse = await memberClient.PatchAsJsonAsync(
            $"/api/projects/{projectA.Id}/issues/{inProgressIssue.Id}/status",
            new UpdateIssueStatusRequest { Status = IssueStatus.Done },
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, patchResponse.StatusCode);

        var updatedDashboard = await ownerClient.GetFromJsonAsync<ProjectDashboardReportDto>(
            $"/api/projects/{projectA.Id}/reports/dashboard?sprintId={sprint1.Id}",
            JsonOptions);
        Assert.NotNull(updatedDashboard);
        Assert.Equal(50.0, updatedDashboard!.ProjectProgress.CompletionRate);
        Assert.Equal(100.0, updatedDashboard.ProjectProgress.StoryPointCompletionRate);
        Assert.Equal(66.67, updatedDashboard.SelectedSprint!.CompletionRate);
        Assert.Equal(100.0, updatedDashboard.SelectedSprint.StoryPointCompletionRate);
        Assert.Equal(1, updatedDashboard.Workload.TotalOpenIssueCount);
        Assert.Equal(0, updatedDashboard.Workload.TotalOpenStoryPoints);
        Assert.Equal(1, updatedDashboard.Workload.TotalUnestimatedOpenIssueCount);
    }

    [Fact]
    public async Task GetSprintReport_CompletedSprint_PreservesHistoricalScopeAfterRolloverUpdatesAndArchiving()
    {
        using var factory = CreateFactory();
        using var ownerClient = factory.CreateClient();

        await RegisterAndAuthorizeAsync(ownerClient, "hist-owner@example.com");
        var project = await CreateProjectAsync(ownerClient, "Historical Project", "HST");

        var sprint1 = await CreateSprintAsync(ownerClient, project.Id, "Sprint 1");
        var sprint2 = await CreateSprintAsync(ownerClient, project.Id, "Sprint 2");

        var doneIssue = await CreateIssueAsync(ownerClient, project.Id, new CreateIssueRequest
        {
            Title = "Finished in Sprint 1",
            Status = IssueStatus.Done,
            StoryPoints = 5
        });
        var rolledInProgress = await CreateIssueAsync(ownerClient, project.Id, new CreateIssueRequest
        {
            Title = "Rolled over in progress",
            Status = IssueStatus.InProgress,
            StoryPoints = 3
        });
        var rolledToDoUnestimated = await CreateIssueAsync(ownerClient, project.Id, new CreateIssueRequest
        {
            Title = "Rolled over unestimated",
            Status = IssueStatus.ToDo,
            StoryPoints = null
        });

        await MoveIssueToSprintAsync(ownerClient, project.Id, doneIssue.Id, sprint1.Id);
        await MoveIssueToSprintAsync(ownerClient, project.Id, rolledInProgress.Id, sprint1.Id);
        await MoveIssueToSprintAsync(ownerClient, project.Id, rolledToDoUnestimated.Id, sprint1.Id);

        await StartSprintAsync(ownerClient, project.Id, sprint1.Id);

        // Complete Sprint 1, rolling unfinished issues to Sprint 2.
        var completeResponse = await ownerClient.PostAsJsonAsync(
            $"/api/projects/{project.Id}/sprints/{sprint1.Id}/complete",
            new CompleteSprintRequest { TargetSprintId = sprint2.Id },
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, completeResponse.StatusCode);

        // Mutate post-completion state: finish rolledInProgress in Sprint 2 and change its story points,
        // and archive doneIssue that stayed in Sprint 1.
        var updateRolledResponse = await ownerClient.PutAsJsonAsync(
            $"/api/projects/{project.Id}/issues/{rolledInProgress.Id}",
            new UpdateIssueRequest
            {
                Type = IssueType.Task,
                Title = "Rolled over in progress",
                Status = IssueStatus.Done,
                Priority = IssuePriority.Medium,
                StoryPoints = 8
            },
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, updateRolledResponse.StatusCode);

        var archiveDoneResponse = await ownerClient.PostAsync(
            $"/api/projects/{project.Id}/issues/{doneIssue.Id}/archive",
            null);
        Assert.Equal(HttpStatusCode.OK, archiveDoneResponse.StatusCode);

        // Verify Sprint 1 preserves its historical scope at completion.
        var sprint1Report = await ownerClient.GetFromJsonAsync<SprintProgressReportDto>(
            $"/api/projects/{project.Id}/reports/sprints/{sprint1.Id}",
            JsonOptions);
        Assert.NotNull(sprint1Report);
        Assert.True(sprint1Report!.IsHistoricalScope);
        Assert.Equal(SprintStatus.Completed, sprint1Report.Status);
        Assert.Equal(3, sprint1Report.TotalIssueCount);
        Assert.Equal(1, sprint1Report.DoneCount);
        Assert.Equal(1, sprint1Report.InProgressCount);
        Assert.Equal(1, sprint1Report.ToDoCount);
        Assert.Equal(2, sprint1Report.RolledOverIssueCount);
        Assert.Equal(33.33, sprint1Report.CompletionRate);
        Assert.Equal(8, sprint1Report.TotalStoryPoints);
        Assert.Equal(5, sprint1Report.CompletedStoryPoints);
        Assert.Equal(3, sprint1Report.RemainingStoryPoints);
        Assert.Equal(62.5, sprint1Report.StoryPointCompletionRate);
        Assert.Equal(2, sprint1Report.EstimatedIssueCount);
        Assert.Equal(1, sprint1Report.UnestimatedIssueCount);

        // Verify Sprint 2 reflects current live scope of the rolled-over issues.
        var sprint2Report = await ownerClient.GetFromJsonAsync<SprintProgressReportDto>(
            $"/api/projects/{project.Id}/reports/sprints/{sprint2.Id}",
            JsonOptions);
        Assert.NotNull(sprint2Report);
        Assert.False(sprint2Report!.IsHistoricalScope);
        Assert.Equal(2, sprint2Report.TotalIssueCount);
        Assert.Equal(1, sprint2Report.DoneCount);
        Assert.Equal(1, sprint2Report.ToDoCount);
        Assert.Equal(50.0, sprint2Report.CompletionRate);
        Assert.Equal(8, sprint2Report.TotalStoryPoints);
        Assert.Equal(8, sprint2Report.CompletedStoryPoints);
        Assert.Equal(100.0, sprint2Report.StoryPointCompletionRate);
    }

    [Fact]
    public async Task ReportEndpoints_EnforceRolesRemovedMemberAndCrossProjectFilterValidation()
    {
        using var factory = CreateFactory();
        using var unauthClient = factory.CreateClient();
        using var ownerClient = factory.CreateClient();
        using var adminClient = factory.CreateClient();
        using var memberClient = factory.CreateClient();
        using var viewerClient = factory.CreateClient();
        using var outsiderClient = factory.CreateClient();

        await RegisterAndAuthorizeAsync(ownerClient, "rbac-owner@example.com");
        var admin = await RegisterAndAuthorizeAsync(adminClient, "rbac-admin@example.com");
        var member = await RegisterAndAuthorizeAsync(memberClient, "rbac-member@example.com");
        var viewer = await RegisterAndAuthorizeAsync(viewerClient, "rbac-viewer@example.com");
        var outsider = await RegisterAndAuthorizeAsync(outsiderClient, "rbac-outsider@example.com");

        var projectA = await CreateProjectAsync(ownerClient, "Secured Project", "SEC");
        var projectB = await CreateProjectAsync(outsiderClient, "Outsider Project", "OUT");
        var projectBSprint = await CreateSprintAsync(outsiderClient, projectB.Id, "Outsider Sprint");

        await AddMemberAsync(ownerClient, projectA.Id, admin.Email, ProjectRole.Admin);
        var addedMember = await AddMemberAsync(ownerClient, projectA.Id, member.Email, ProjectRole.Member);
        await AddMemberAsync(ownerClient, projectA.Id, viewer.Email, ProjectRole.Viewer);

        var sprintA = await CreateSprintAsync(ownerClient, projectA.Id, "Secured Sprint");
        await CreateIssueAsync(ownerClient, projectA.Id, new CreateIssueRequest
        {
            Title = "Assigned to member",
            AssigneeUserId = member.Id,
            StoryPoints = 5
        });

        // Unauthenticated requests are rejected with 401.
        var unauthResponse = await unauthClient.GetAsync($"/api/projects/{projectA.Id}/reports/dashboard");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthResponse.StatusCode);

        // Owner, Admin, Member, and Viewer can all read reports.
        foreach (var client in new[] { ownerClient, adminClient, memberClient, viewerClient })
        {
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/projects/{projectA.Id}/reports/dashboard")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/projects/{projectA.Id}/reports/sprints/{sprintA.Id}")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/projects/{projectA.Id}/reports/workload")).StatusCode);
        }

        // Non-member gets 404 on all report endpoints.
        Assert.Equal(HttpStatusCode.NotFound, (await outsiderClient.GetAsync($"/api/projects/{projectA.Id}/reports/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outsiderClient.GetAsync($"/api/projects/{projectA.Id}/reports/sprints/{sprintA.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outsiderClient.GetAsync($"/api/projects/{projectA.Id}/reports/workload")).StatusCode);

        // Cross-project sprintId and guessed sprintId are rejected with 404.
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await ownerClient.GetAsync($"/api/projects/{projectA.Id}/reports/dashboard?sprintId={projectBSprint.Id}")).StatusCode);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await ownerClient.GetAsync($"/api/projects/{projectA.Id}/reports/sprints/{projectBSprint.Id}")).StatusCode);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await ownerClient.GetAsync($"/api/projects/{projectA.Id}/reports/workload?sprintId=999999")).StatusCode);

        // Cross-project / non-member assigneeUserId filter is rejected with 400.
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await ownerClient.GetAsync($"/api/projects/{projectA.Id}/reports/dashboard?assigneeUserId={Uri.EscapeDataString(outsider.Id)}")).StatusCode);
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await ownerClient.GetAsync($"/api/projects/{projectA.Id}/reports/workload?assigneeUserId={Uri.EscapeDataString(outsider.Id)}")).StatusCode);

        // Removing member revokes report access immediately and unassigns their open issue.
        var removeResponse = await ownerClient.DeleteAsync($"/api/projects/{projectA.Id}/members/{addedMember.Id}");
        Assert.Equal(HttpStatusCode.NoContent, removeResponse.StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await memberClient.GetAsync($"/api/projects/{projectA.Id}/reports/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await memberClient.GetAsync($"/api/projects/{projectA.Id}/reports/workload")).StatusCode);

        // Filtering workload by 'unassigned' now shows the unassigned open issue.
        var unassignedWorkload = await ownerClient.GetFromJsonAsync<ProjectWorkloadSummaryDto>(
            $"/api/projects/{projectA.Id}/reports/workload?assigneeUserId=unassigned",
            JsonOptions);
        Assert.NotNull(unassignedWorkload);
        Assert.Empty(unassignedWorkload!.Members);
        Assert.Equal(1, unassignedWorkload.TotalOpenIssueCount);
        Assert.Equal(5, unassignedWorkload.TotalOpenStoryPoints);
        Assert.Equal(1, unassignedWorkload.Unassigned.OpenIssueCount);
        Assert.Equal(5, unassignedWorkload.Unassigned.OpenStoryPoints);
    }

    [Fact]
    public async Task EndToEndMultiUserWorkflow_CreateAssignPlanBoardCommentLinkCompleteAndInspectReports()
    {
        using var factory = CreateFactory();
        using var ownerClient = factory.CreateClient();
        using var memberClient = factory.CreateClient();
        using var viewerClient = factory.CreateClient();

        var owner = await RegisterAndAuthorizeAsync(ownerClient, "e2e-owner@example.com");
        var member = await RegisterAndAuthorizeAsync(memberClient, "e2e-member@example.com");
        var viewer = await RegisterAndAuthorizeAsync(viewerClient, "e2e-viewer@example.com");

        var project = await CreateProjectAsync(ownerClient, "Delivery E2E", "DEL");
        await AddMemberAsync(ownerClient, project.Id, member.Email, ProjectRole.Member);
        await AddMemberAsync(ownerClient, project.Id, viewer.Email, ProjectRole.Viewer);

        var issue1 = await CreateIssueAsync(ownerClient, project.Id, new CreateIssueRequest
        {
            Type = IssueType.Story,
            Title = "Build reporting API",
            StoryPoints = 5,
            AssigneeUserId = member.Id
        });
        var issue2 = await CreateIssueAsync(memberClient, project.Id, new CreateIssueRequest
        {
            Type = IssueType.Task,
            Title = "Polish dashboard UI",
            StoryPoints = 3,
            AssigneeUserId = owner.Id
        });

        var sprint = await CreateSprintAsync(ownerClient, project.Id, "Sprint Alpha");
        var movedIssue1 = await MoveIssueToSprintAsync(ownerClient, project.Id, issue1.Id, sprint.Id);
        await MoveIssueToSprintAsync(ownerClient, project.Id, issue2.Id, sprint.Id);
        await StartSprintAsync(ownerClient, project.Id, sprint.Id);

        // Move issue1 to Done on board
        var statusResponse = await memberClient.PatchAsJsonAsync(
            $"/api/projects/{project.Id}/issues/{issue1.Id}/status",
            new UpdateIssueStatusRequest { Status = IssueStatus.Done, Version = movedIssue1.Version },
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, statusResponse.StatusCode);

        // Comment and link issues
        var commentResponse = await memberClient.PostAsJsonAsync(
            $"/api/projects/{project.Id}/issues/{issue1.Id}/comments",
            new CreateIssueCommentRequest { Body = "Completed and ready for review", MentionedUserIds = new[] { owner.Id } },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, commentResponse.StatusCode);

        var linkResponse = await memberClient.PostAsJsonAsync(
            $"/api/projects/{project.Id}/issues/{issue1.Id}/links",
            new CreateIssueLinkRequest { TargetIssueId = issue2.Id, LinkType = IssueLinkType.RelatesTo },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, linkResponse.StatusCode);

        // Complete sprint (issue2 rolls over to backlog)
        var completeResponse = await ownerClient.PostAsJsonAsync(
            $"/api/projects/{project.Id}/sprints/{sprint.Id}/complete",
            new CompleteSprintRequest { TargetSprintId = null },
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, completeResponse.StatusCode);

        // Viewer inspects dashboard report
        var viewerDashboard = await viewerClient.GetFromJsonAsync<ProjectDashboardReportDto>(
            $"/api/projects/{project.Id}/reports/dashboard",
            JsonOptions);
        Assert.NotNull(viewerDashboard);
        Assert.Equal(ProjectRole.Viewer, viewerDashboard!.CurrentUserRole);
        Assert.Equal(2, viewerDashboard.ProjectProgress.TotalIssueCount);
        Assert.Equal(1, viewerDashboard.ProjectProgress.DoneCount);
        Assert.Equal(1, viewerDashboard.ProjectProgress.ToDoCount);
        Assert.Equal(1, viewerDashboard.ProjectProgress.BacklogIssueCount);
        Assert.Equal(50.0, viewerDashboard.ProjectProgress.CompletionRate);
        Assert.Equal(62.5, viewerDashboard.ProjectProgress.StoryPointCompletionRate);

        var completedSprint = Assert.Single(viewerDashboard.Sprints);
        Assert.True(completedSprint.IsHistoricalScope);
        Assert.Equal(2, completedSprint.TotalIssueCount);
        Assert.Equal(1, completedSprint.DoneCount);
        Assert.Equal(1, completedSprint.RolledOverIssueCount);
        Assert.Equal(50.0, completedSprint.CompletionRate);
        Assert.Equal(62.5, completedSprint.StoryPointCompletionRate);

        // Owner still has 1 open issue (3 pts) in active workload; personal Todo stats remain 0
        var ownerWorkload = viewerDashboard.Workload.Members.Single(m => m.UserId == owner.Id);
        Assert.Equal(1, ownerWorkload.OpenIssueCount);
        Assert.Equal(3, ownerWorkload.OpenStoryPoints);

        var todoStats = await ownerClient.GetFromJsonAsync<TodoStatisticsDto>("/api/todos/statistics", JsonOptions);
        Assert.NotNull(todoStats);
        Assert.Equal(0, todoStats!.TotalCount);
    }

    private WebApplicationFactory<Program> CreateFactory()
    {
        var dbPath = Path.Combine(_tempDirectory, "todoapp-reports-tests.db");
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

    private static async Task<AuthUserDto> RegisterAndAuthorizeAsync(HttpClient client, string email)
    {
        var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest { Email = email, Password = "Password123!" },
            JsonOptions);
        response.EnsureSuccessStatusCode();
        var session = (await response.Content.ReadFromJsonAsync<AuthSessionResponse>(JsonOptions))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        return session.User;
    }

    private static async Task<ProjectDto> CreateProjectAsync(HttpClient client, string name, string key)
    {
        var response = await client.PostAsJsonAsync(
            "/api/projects",
            new CreateProjectRequest { Name = name, Key = key },
            JsonOptions);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ProjectDto>(JsonOptions))!;
    }

    private static async Task<ProjectMemberDto> AddMemberAsync(
        HttpClient client,
        int projectId,
        string email,
        ProjectRole role)
    {
        var response = await client.PostAsJsonAsync(
            $"/api/projects/{projectId}/members",
            new AddProjectMemberRequest { Email = email, Role = role },
            JsonOptions);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ProjectMemberDto>(JsonOptions))!;
    }

    private static async Task<IssueDto> CreateIssueAsync(
        HttpClient client,
        int projectId,
        CreateIssueRequest request)
    {
        var response = await client.PostAsJsonAsync(
            $"/api/projects/{projectId}/issues",
            request,
            JsonOptions);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<IssueDto>(JsonOptions))!;
    }

    private static async Task<SprintDto> CreateSprintAsync(HttpClient client, int projectId, string name)
    {
        var response = await client.PostAsJsonAsync(
            $"/api/projects/{projectId}/sprints",
            new CreateSprintRequest { Name = name },
            JsonOptions);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<SprintDto>(JsonOptions))!;
    }

    private static async Task StartSprintAsync(HttpClient client, int projectId, int sprintId)
    {
        var response = await client.PostAsJsonAsync(
            $"/api/projects/{projectId}/sprints/{sprintId}/start",
            new StartSprintRequest(),
            JsonOptions);
        response.EnsureSuccessStatusCode();
    }

    private static async Task<IssueDto> MoveIssueToSprintAsync(
        HttpClient client,
        int projectId,
        int issueId,
        int? sprintId)
    {
        var response = await client.PutAsJsonAsync(
            $"/api/projects/{projectId}/issues/{issueId}/sprint",
            new MoveIssueToSprintRequest { SprintId = sprintId },
            JsonOptions);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<IssueDto>(JsonOptions))!;
    }
}
