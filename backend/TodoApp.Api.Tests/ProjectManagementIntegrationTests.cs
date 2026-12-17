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
/// Integration tests for project workspaces, membership management, role-based authorization,
/// archive/restore lifecycle, and cross-project/removed-member denial.
/// </summary>
public sealed class ProjectManagementIntegrationTests : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = TodoJsonOptions.CreateDefault();
    private readonly string _tempDirectory;

    public ProjectManagementIntegrationTests()
    {
        _tempDirectory = Path.Combine(
            Path.GetTempPath(),
            $"todoapp-project-tests-{Guid.NewGuid():N}");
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
    public async Task ProjectCrud_AndNormalizedKeyUniqueness_WorkAsExpected()
    {
        using var factory = CreateFactory("project-crud.db");
        using var ownerClient = factory.CreateClient();
        await RegisterAndAuthorizeAsync(ownerClient, "owner@example.com", "Owner User");

        // Create project
        var createResponse = await ownerClient.PostAsJsonAsync("/api/projects", new CreateProjectRequest
        {
            Name = "Core Platform",
            Key = "core",
            Description = "Main platform project"
        }, JsonOptions);

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var created = await createResponse.Content.ReadFromJsonAsync<ProjectDto>(JsonOptions);
        Assert.NotNull(created);
        Assert.Equal("CORE", created!.Key);
        Assert.Equal("Core Platform", created.Name);
        Assert.Equal(ProjectStatus.Active, created.Status);
        Assert.Equal(ProjectRole.Owner, created.CurrentUserRole);

        // Duplicate key (case-insensitive) is rejected with 409 Conflict
        var duplicateResponse = await ownerClient.PostAsJsonAsync("/api/projects", new CreateProjectRequest
        {
            Name = "Another Core",
            Key = "CoRe"
        }, JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, duplicateResponse.StatusCode);

        // Update project name & description (key remains immutable)
        var updateResponse = await ownerClient.PutAsJsonAsync($"/api/projects/{created.Id}", new UpdateProjectRequest
        {
            Name = "Core Platform V2",
            Description = "Updated description"
        }, JsonOptions);
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);
        var updated = await updateResponse.Content.ReadFromJsonAsync<ProjectDto>(JsonOptions);
        Assert.NotNull(updated);
        Assert.Equal("Core Platform V2", updated!.Name);
        Assert.Equal("CORE", updated.Key);

        // List projects
        var list = await ownerClient.GetFromJsonAsync<List<ProjectDto>>("/api/projects", JsonOptions);
        Assert.NotNull(list);
        Assert.Single(list!);
        Assert.Equal(created.Id, list[0].Id);
    }

    [Fact]
    public async Task ArchiveAndRestore_EnforcesReadOnlyArchivedState()
    {
        using var factory = CreateFactory("project-archive.db");
        using var ownerClient = factory.CreateClient();
        await RegisterAndAuthorizeAsync(ownerClient, "owner-archive@example.com", "Owner");

        var createResponse = await ownerClient.PostAsJsonAsync("/api/projects", new CreateProjectRequest
        {
            Name = "Archive Test",
            Key = "ARCH"
        }, JsonOptions);
        var project = await createResponse.Content.ReadFromJsonAsync<ProjectDto>(JsonOptions);
        Assert.NotNull(project);

        // Archive
        var archiveResponse = await ownerClient.PostAsync($"/api/projects/{project!.Id}/archive", null);
        Assert.Equal(HttpStatusCode.OK, archiveResponse.StatusCode);
        var archived = await archiveResponse.Content.ReadFromJsonAsync<ProjectDto>(JsonOptions);
        Assert.Equal(ProjectStatus.Archived, archived!.Status);
        Assert.NotNull(archived.ArchivedAtUtc);

        // Archived project is excluded by default, included when includeArchived=true
        var activeOnly = await ownerClient.GetFromJsonAsync<List<ProjectDto>>("/api/projects", JsonOptions);
        Assert.Empty(activeOnly!);
        var withArchived = await ownerClient.GetFromJsonAsync<List<ProjectDto>>("/api/projects?includeArchived=true", JsonOptions);
        Assert.Single(withArchived!);

        // Archived project rejects ordinary mutations
        var updateWhileArchived = await ownerClient.PutAsJsonAsync($"/api/projects/{project.Id}", new UpdateProjectRequest
        {
            Name = "Should Fail"
        }, JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, updateWhileArchived.StatusCode);

        // Restore
        var restoreResponse = await ownerClient.PostAsync($"/api/projects/{project.Id}/restore", null);
        Assert.Equal(HttpStatusCode.OK, restoreResponse.StatusCode);
        var restored = await restoreResponse.Content.ReadFromJsonAsync<ProjectDto>(JsonOptions);
        Assert.Equal(ProjectStatus.Active, restored!.Status);
        Assert.Null(restored.ArchivedAtUtc);
    }

    [Fact]
    public async Task MembershipAndRbac_EnforcesRoleMatrix_AndDeniesNonMembersAndRemovedMembers()
    {
        using var factory = CreateFactory("project-rbac.db");
        using var ownerClient = factory.CreateClient();
        using var adminClient = factory.CreateClient();
        using var viewerClient = factory.CreateClient();
        using var outsiderClient = factory.CreateClient();

        await RegisterAndAuthorizeAsync(ownerClient, "owner-rbac@example.com", "Owner");
        await RegisterAndAuthorizeAsync(adminClient, "admin-rbac@example.com", "Admin");
        await RegisterAndAuthorizeAsync(viewerClient, "viewer-rbac@example.com", "Viewer");
        await RegisterAndAuthorizeAsync(outsiderClient, "outsider-rbac@example.com", "Outsider");

        var createResponse = await ownerClient.PostAsJsonAsync("/api/projects", new CreateProjectRequest
        {
            Name = "RBAC Project",
            Key = "RBAC"
        }, JsonOptions);
        var project = (await createResponse.Content.ReadFromJsonAsync<ProjectDto>(JsonOptions))!;

        // Outsider cannot read project or members
        Assert.Equal(HttpStatusCode.NotFound, (await outsiderClient.GetAsync($"/api/projects/{project.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outsiderClient.GetAsync($"/api/projects/{project.Id}/members")).StatusCode);

        // Owner adds Admin and Viewer
        var addAdmin = await ownerClient.PostAsJsonAsync($"/api/projects/{project.Id}/members", new AddProjectMemberRequest
        {
            Email = "admin-rbac@example.com",
            Role = ProjectRole.Admin
        }, JsonOptions);
        Assert.Equal(HttpStatusCode.Created, addAdmin.StatusCode);
        var adminMember = (await addAdmin.Content.ReadFromJsonAsync<ProjectMemberDto>(JsonOptions))!;

        var addViewer = await ownerClient.PostAsJsonAsync($"/api/projects/{project.Id}/members", new AddProjectMemberRequest
        {
            Email = "viewer-rbac@example.com",
            Role = ProjectRole.Viewer
        }, JsonOptions);
        Assert.Equal(HttpStatusCode.Created, addViewer.StatusCode);
        var viewerMember = (await addViewer.Content.ReadFromJsonAsync<ProjectMemberDto>(JsonOptions))!;

        // Cannot add member as Owner
        var addOwner = await ownerClient.PostAsJsonAsync($"/api/projects/{project.Id}/members", new AddProjectMemberRequest
        {
            Email = "outsider-rbac@example.com",
            Role = ProjectRole.Owner
        }, JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, addOwner.StatusCode);

        // Viewer can read project & members, but cannot update settings or add members
        Assert.Equal(HttpStatusCode.OK, (await viewerClient.GetAsync($"/api/projects/{project.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewerClient.PutAsJsonAsync($"/api/projects/{project.Id}", new UpdateProjectRequest { Name = "Nope" }, JsonOptions)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewerClient.PostAsJsonAsync($"/api/projects/{project.Id}/members", new AddProjectMemberRequest { Email = "outsider-rbac@example.com", Role = ProjectRole.Member }, JsonOptions)).StatusCode);

        // Admin can update project settings and promote Viewer to Member
        Assert.Equal(HttpStatusCode.OK, (await adminClient.PutAsJsonAsync($"/api/projects/{project.Id}", new UpdateProjectRequest { Name = "RBAC Updated" }, JsonOptions)).StatusCode);
        var promoteViewer = await adminClient.PatchAsJsonAsync($"/api/projects/{project.Id}/members/{viewerMember.Id}", new UpdateProjectMemberRoleRequest { Role = ProjectRole.Member }, JsonOptions);
        Assert.Equal(HttpStatusCode.OK, promoteViewer.StatusCode);

        // Owner cannot be demoted or removed
        var members = (await ownerClient.GetFromJsonAsync<List<ProjectMemberDto>>($"/api/projects/{project.Id}/members", JsonOptions))!;
        var ownerMember = members.Single(m => m.Role == ProjectRole.Owner);
        Assert.Equal(HttpStatusCode.Forbidden, (await adminClient.PatchAsJsonAsync($"/api/projects/{project.Id}/members/{ownerMember.Id}", new UpdateProjectMemberRoleRequest { Role = ProjectRole.Admin }, JsonOptions)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await adminClient.DeleteAsync($"/api/projects/{project.Id}/members/{ownerMember.Id}")).StatusCode);

        // Remove viewer and verify immediate denial
        Assert.Equal(HttpStatusCode.NoContent, (await ownerClient.DeleteAsync($"/api/projects/{project.Id}/members/{viewerMember.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await viewerClient.GetAsync($"/api/projects/{project.Id}")).StatusCode);

        // Admin still has access
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync($"/api/projects/{project.Id}")).StatusCode);
        Assert.NotEqual(0, adminMember.Id);
    }

    private WebApplicationFactory<Program> CreateFactory(string databaseFileName)
    {
        var dbPath = Path.Combine(_tempDirectory, databaseFileName);
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, configBuilder) =>
            {
                configBuilder.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = $"Data Source={dbPath}",
                    ["Auth:JwtSigningKey"] = "integration-test-signing-key-with-at-least-32-chars",
                    ["Auth:RateLimitPermitCount"] = "1000",
                    ["Auth:RateLimitWindowSeconds"] = "60",
                    ["Persistence:ApplyMigrationsOnStartup"] = "true"
                });
            });
        });
    }

    private static async Task RegisterAndAuthorizeAsync(HttpClient client, string email, string displayName)
    {
        var response = await client.PostAsJsonAsync(TodoApiRoutes.AuthRegister, new
        {
            email,
            password = "Password123!",
            displayName
        }, JsonOptions);

        response.EnsureSuccessStatusCode();
        var auth = await response.Content.ReadFromJsonAsync<AuthSessionResponse>(JsonOptions);
        Assert.NotNull(auth);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
    }
}
