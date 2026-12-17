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
/// Integration tests for issue links, inverse/symmetric normalization,
/// blocking cycle detection, unfinished blocker indicators, and project role authorization.
/// </summary>
public sealed class IssueLinksIntegrationTests : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = TodoJsonOptions.CreateDefault();
    private readonly string _tempDirectory;

    public IssueLinksIntegrationTests()
    {
        _tempDirectory = Path.Combine(
            Path.GetTempPath(),
            $"todoapp-issue-link-tests-{Guid.NewGuid():N}");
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
    public async Task IssueLinks_BlocksAndIsBlockedBy_NormalizeInverseAndUpdateUnfinishedBlockerIndicator()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var owner = await RegisterUserAsync(client, "owner@example.com", "Owner User");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.AccessToken);

        var project = await CreateProjectAsync(client, "Core Platform", "CORE");
        var blocker = await CreateIssueAsync(client, project.Id, new CreateIssueRequest { Title = "Blocker issue" });
        var blocked = await CreateIssueAsync(client, project.Id, new CreateIssueRequest { Title = "Blocked issue" });

        var createResponse = await client.PostAsJsonAsync(
            $"/api/projects/{project.Id}/issues/{blocker.Id}/links",
            new CreateIssueLinkRequest { TargetIssueId = blocked.Id, LinkType = IssueLinkType.Blocks },
            JsonOptions);

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var createdLink = await createResponse.Content.ReadFromJsonAsync<IssueLinkDto>(JsonOptions);
        Assert.NotNull(createdLink);
        Assert.Equal(IssueLinkType.Blocks, createdLink!.RelationType);
        Assert.Equal(blocked.Id, createdLink.LinkedIssueId);
        Assert.False(createdLink.IsUnfinishedBlocker);

        // Inverse view from blocked issue
        var blockedLinks = await client.GetFromJsonAsync<List<IssueLinkDto>>(
            $"/api/projects/{project.Id}/issues/{blocked.Id}/links",
            JsonOptions);
        Assert.NotNull(blockedLinks);
        Assert.Single(blockedLinks!);
        Assert.Equal(IssueLinkType.IsBlockedBy, blockedLinks[0].RelationType);
        Assert.Equal(blocker.Id, blockedLinks[0].LinkedIssueId);
        Assert.True(blockedLinks[0].IsUnfinishedBlocker);

        // Complete the blocker issue -> indicator becomes false without changing blocked issue status
        var updateResponse = await client.PutAsJsonAsync(
            $"/api/projects/{project.Id}/issues/{blocker.Id}",
            new UpdateIssueRequest
            {
                Type = blocker.Type,
                Title = blocker.Title,
                Status = IssueStatus.Done,
                Priority = blocker.Priority,
                Version = blocker.Version
            },
            JsonOptions);
        updateResponse.EnsureSuccessStatusCode();

        var refreshedBlockedLinks = await client.GetFromJsonAsync<List<IssueLinkDto>>(
            $"/api/projects/{project.Id}/issues/{blocked.Id}/links",
            JsonOptions);
        Assert.NotNull(refreshedBlockedLinks);
        Assert.Single(refreshedBlockedLinks!);
        Assert.False(refreshedBlockedLinks[0].IsUnfinishedBlocker);

        // Delete link
        var deleteResponse = await client.DeleteAsync(
            $"/api/projects/{project.Id}/issues/{blocked.Id}/links/{createdLink.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);

        var afterDelete = await client.GetFromJsonAsync<List<IssueLinkDto>>(
            $"/api/projects/{project.Id}/issues/{blocker.Id}/links",
            JsonOptions);
        Assert.NotNull(afterDelete);
        Assert.Empty(afterDelete!);
    }

    [Fact]
    public async Task IssueLinks_RejectsSelfLinksDuplicatesCyclesAndCrossProjectLinks()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var owner = await RegisterUserAsync(client, "owner@example.com", "Owner User");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.AccessToken);

        var projectA = await CreateProjectAsync(client, "Project Alpha", "ALPHA");
        var projectB = await CreateProjectAsync(client, "Project Beta", "BETA");

        var a1 = await CreateIssueAsync(client, projectA.Id, new CreateIssueRequest { Title = "Alpha 1" });
        var a2 = await CreateIssueAsync(client, projectA.Id, new CreateIssueRequest { Title = "Alpha 2" });
        var a3 = await CreateIssueAsync(client, projectA.Id, new CreateIssueRequest { Title = "Alpha 3" });
        var b1 = await CreateIssueAsync(client, projectB.Id, new CreateIssueRequest { Title = "Beta 1" });

        // Self-link
        var selfResponse = await client.PostAsJsonAsync(
            $"/api/projects/{projectA.Id}/issues/{a1.Id}/links",
            new CreateIssueLinkRequest { TargetIssueId = a1.Id, LinkType = IssueLinkType.RelatesTo },
            JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, selfResponse.StatusCode);

        // Cross-project link
        var crossResponse = await client.PostAsJsonAsync(
            $"/api/projects/{projectA.Id}/issues/{a1.Id}/links",
            new CreateIssueLinkRequest { TargetIssueId = b1.Id, LinkType = IssueLinkType.RelatesTo },
            JsonOptions);
        Assert.Equal(HttpStatusCode.NotFound, crossResponse.StatusCode);

        // Symmetric RelatesTo duplicate
        var relatesCreate = await client.PostAsJsonAsync(
            $"/api/projects/{projectA.Id}/issues/{a1.Id}/links",
            new CreateIssueLinkRequest { TargetIssueId = a2.Id, LinkType = IssueLinkType.RelatesTo },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, relatesCreate.StatusCode);

        var relatesDup = await client.PostAsJsonAsync(
            $"/api/projects/{projectA.Id}/issues/{a2.Id}/links",
            new CreateIssueLinkRequest { TargetIssueId = a1.Id, LinkType = IssueLinkType.RelatesTo },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, relatesDup.StatusCode);

        // Blocking cycle: a1 -> a2 -> a3 -> a1
        var link1 = await client.PostAsJsonAsync(
            $"/api/projects/{projectA.Id}/issues/{a1.Id}/links",
            new CreateIssueLinkRequest { TargetIssueId = a2.Id, LinkType = IssueLinkType.Blocks },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, link1.StatusCode);

        // Inverse duplicate: a2 isBlockedBy a1
        var inverseDup = await client.PostAsJsonAsync(
            $"/api/projects/{projectA.Id}/issues/{a2.Id}/links",
            new CreateIssueLinkRequest { TargetIssueId = a1.Id, LinkType = IssueLinkType.IsBlockedBy },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, inverseDup.StatusCode);

        var link2 = await client.PostAsJsonAsync(
            $"/api/projects/{projectA.Id}/issues/{a2.Id}/links",
            new CreateIssueLinkRequest { TargetIssueId = a3.Id, LinkType = IssueLinkType.Blocks },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, link2.StatusCode);

        var cycleResponse = await client.PostAsJsonAsync(
            $"/api/projects/{projectA.Id}/issues/{a3.Id}/links",
            new CreateIssueLinkRequest { TargetIssueId = a1.Id, LinkType = IssueLinkType.Blocks },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, cycleResponse.StatusCode);
    }

    [Fact]
    public async Task IssueLinks_EnforcesProjectMembershipAndRolePolicies()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var owner = await RegisterUserAsync(client, "owner@example.com", "Owner User");
        var member = await RegisterUserAsync(client, "member@example.com", "Member User");
        var viewer = await RegisterUserAsync(client, "viewer@example.com", "Viewer User");
        var outsider = await RegisterUserAsync(client, "outsider@example.com", "Outsider User");

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.AccessToken);
        var project = await CreateProjectAsync(client, "Auth Project", "AUTH");
        await AddMemberAsync(client, project.Id, "member@example.com", ProjectRole.Member);
        await AddMemberAsync(client, project.Id, "viewer@example.com", ProjectRole.Viewer);

        var issue1 = await CreateIssueAsync(client, project.Id, new CreateIssueRequest { Title = "Issue 1" });
        var issue2 = await CreateIssueAsync(client, project.Id, new CreateIssueRequest { Title = "Issue 2" });

        // Viewer cannot create
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", viewer.AccessToken);
        var viewerCreate = await client.PostAsJsonAsync(
            $"/api/projects/{project.Id}/issues/{issue1.Id}/links",
            new CreateIssueLinkRequest { TargetIssueId = issue2.Id, LinkType = IssueLinkType.RelatesTo },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, viewerCreate.StatusCode);

        // Member can create
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", member.AccessToken);
        var memberCreate = await client.PostAsJsonAsync(
            $"/api/projects/{project.Id}/issues/{issue1.Id}/links",
            new CreateIssueLinkRequest { TargetIssueId = issue2.Id, LinkType = IssueLinkType.RelatesTo },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, memberCreate.StatusCode);
        var created = await memberCreate.Content.ReadFromJsonAsync<IssueLinkDto>(JsonOptions);

        // Viewer can read, cannot delete
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", viewer.AccessToken);
        var viewerGet = await client.GetAsync($"/api/projects/{project.Id}/issues/{issue1.Id}/links");
        Assert.Equal(HttpStatusCode.OK, viewerGet.StatusCode);

        var viewerDelete = await client.DeleteAsync($"/api/projects/{project.Id}/issues/{issue1.Id}/links/{created!.Id}");
        Assert.Equal(HttpStatusCode.Forbidden, viewerDelete.StatusCode);

        // Outsider gets NotFound
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", outsider.AccessToken);
        var outsiderGet = await client.GetAsync($"/api/projects/{project.Id}/issues/{issue1.Id}/links");
        Assert.Equal(HttpStatusCode.NotFound, outsiderGet.StatusCode);
    }

    private WebApplicationFactory<Program> CreateFactory()
    {
        var dbPath = Path.Combine(_tempDirectory, "todoapp-issue-links.db");
        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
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

    private static async Task AddMemberAsync(HttpClient client, int projectId, string email, ProjectRole role)
    {
        var response = await client.PostAsJsonAsync($"/api/projects/{projectId}/members", new AddProjectMemberRequest
        {
            Email = email,
            Role = role
        }, JsonOptions);
        response.EnsureSuccessStatusCode();
    }

    private static async Task<IssueDto> CreateIssueAsync(HttpClient client, int projectId, CreateIssueRequest request)
    {
        var response = await client.PostAsJsonAsync($"/api/projects/{projectId}/issues", request, JsonOptions);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<IssueDto>(JsonOptions))!;
    }
}
