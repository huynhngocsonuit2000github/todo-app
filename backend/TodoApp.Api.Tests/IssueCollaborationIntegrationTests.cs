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
/// Integration tests for issue comments, member mention validation,
/// comment ownership &amp; moderation, role-based authorization, and activity history.
/// </summary>
public sealed class IssueCollaborationIntegrationTests : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = TodoJsonOptions.CreateDefault();
    private readonly string _tempDirectory;

    public IssueCollaborationIntegrationTests()
    {
        _tempDirectory = Path.Combine(
            Path.GetTempPath(),
            $"todoapp-issue-collab-tests-{Guid.NewGuid():N}");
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
    public async Task Comments_CreateEditDeleteAndModerate_EnforceOwnershipAndRoleRules()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var owner = await RegisterUserAsync(client, "owner@example.com", "Owner User");
        var admin = await RegisterUserAsync(client, "admin@example.com", "Admin User");
        var member = await RegisterUserAsync(client, "member@example.com", "Member User");
        var viewer = await RegisterUserAsync(client, "viewer@example.com", "Viewer User");
        var outsider = await RegisterUserAsync(client, "outsider@example.com", "Outsider User");

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.AccessToken);
        var project = await CreateProjectAsync(client, "Collaboration Project", "COL");
        await AddMemberAsync(client, project.Id, "admin@example.com", ProjectRole.Admin);
        await AddMemberAsync(client, project.Id, "member@example.com", ProjectRole.Member);
        await AddMemberAsync(client, project.Id, "viewer@example.com", ProjectRole.Viewer);

        var issue = await CreateIssueAsync(client, project.Id, new CreateIssueRequest { Title = "Discuss API" });

        // Viewer cannot post comments
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", viewer.AccessToken);
        var viewerPost = await client.PostAsJsonAsync(
            $"/api/projects/{project.Id}/issues/{issue.Id}/comments",
            new CreateIssueCommentRequest { Body = "Viewer comment" },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, viewerPost.StatusCode);

        // Outsider gets NotFound
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", outsider.AccessToken);
        var outsiderGet = await client.GetAsync($"/api/projects/{project.Id}/issues/{issue.Id}/comments");
        Assert.Equal(HttpStatusCode.NotFound, outsiderGet.StatusCode);

        // Member can create a comment with a valid same-project mention
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", member.AccessToken);
        var createResp = await client.PostAsJsonAsync(
            $"/api/projects/{project.Id}/issues/{issue.Id}/comments",
            new CreateIssueCommentRequest
            {
                Body = "Please review @Owner User",
                MentionedUserIds = new[] { owner.User.Id }
            },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var created = await createResp.Content.ReadFromJsonAsync<IssueCommentDto>(JsonOptions);
        Assert.NotNull(created);
        Assert.Equal("Please review @Owner User", created!.Body);
        Assert.False(created.IsEdited);
        Assert.Single(created.Mentions);
        Assert.Equal(owner.User.Id, created.Mentions[0].UserId);

        // Member can edit own comment
        var editResp = await client.PutAsJsonAsync(
            $"/api/projects/{project.Id}/issues/{issue.Id}/comments/{created.Id}",
            new UpdateIssueCommentRequest
            {
                Body = "Updated comment",
                MentionedUserIds = new[] { admin.User.Id },
                Version = created.Version
            },
            JsonOptions);
        Assert.Equal(HttpStatusCode.OK, editResp.StatusCode);
        var edited = await editResp.Content.ReadFromJsonAsync<IssueCommentDto>(JsonOptions);
        Assert.NotNull(edited);
        Assert.True(edited!.IsEdited);
        Assert.Equal(2, edited.Version);
        Assert.Single(edited.Mentions);
        Assert.Equal(admin.User.Id, edited.Mentions[0].UserId);

        // Admin cannot edit another member's comment
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admin.AccessToken);
        var adminEdit = await client.PutAsJsonAsync(
            $"/api/projects/{project.Id}/issues/{issue.Id}/comments/{created.Id}",
            new UpdateIssueCommentRequest { Body = "Tampered by admin" },
            JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, adminEdit.StatusCode);

        // Viewer can read comments and history
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", viewer.AccessToken);
        var viewerComments = await client.GetFromJsonAsync<List<IssueCommentDto>>(
            $"/api/projects/{project.Id}/issues/{issue.Id}/comments",
            JsonOptions);
        Assert.NotNull(viewerComments);
        Assert.Single(viewerComments!);

        // Admin can moderate (delete) another member's comment
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admin.AccessToken);
        var adminDelete = await client.DeleteAsync(
            $"/api/projects/{project.Id}/issues/{issue.Id}/comments/{created.Id}");
        Assert.Equal(HttpStatusCode.NoContent, adminDelete.StatusCode);

        // History records creation and comment lifecycle
        var history = await client.GetFromJsonAsync<List<IssueHistoryDto>>(
            $"/api/projects/{project.Id}/issues/{issue.Id}/history",
            JsonOptions);
        Assert.NotNull(history);
        Assert.Contains(history!, h => h.Action == "Created");
        Assert.Contains(history!, h => h.Action == "CommentAdded");
        Assert.Contains(history!, h => h.Action == "CommentEdited");
        Assert.Contains(history!, h => h.Action == "CommentDeleted");
    }

    [Fact]
    public async Task Comments_CrossProjectMention_IsRejected()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var owner = await RegisterUserAsync(client, "owner2@example.com", "Owner Two");
        var otherUser = await RegisterUserAsync(client, "other@example.com", "Other User");

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.AccessToken);
        var project = await CreateProjectAsync(client, "Main Project", "MAIN");
        var issue = await CreateIssueAsync(client, project.Id, new CreateIssueRequest { Title = "Check mentions" });

        var response = await client.PostAsJsonAsync(
            $"/api/projects/{project.Id}/issues/{issue.Id}/comments",
            new CreateIssueCommentRequest
            {
                Body = "Pinging outsider",
                MentionedUserIds = new[] { otherUser.User.Id }
            },
            JsonOptions);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private WebApplicationFactory<Program> CreateFactory()
    {
        var dbPath = Path.Combine(_tempDirectory, "todoapp.db");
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
                    ["Auth:Audience"] = "TodoApp.Tests"
                });
            });
        });
    }

    private static async Task<AuthSessionResponse> RegisterUserAsync(HttpClient client, string email, string displayName)
    {
        _ = displayName;
        var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest
            {
                Email = email,
                Password = "Password123!"
            },
            JsonOptions);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AuthSessionResponse>(JsonOptions))!;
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

    private static async Task AddMemberAsync(HttpClient client, int projectId, string email, ProjectRole role)
    {
        var response = await client.PostAsJsonAsync(
            $"/api/projects/{projectId}/members",
            new AddProjectMemberRequest { Email = email, Role = role },
            JsonOptions);
        response.EnsureSuccessStatusCode();
    }

    private static async Task<IssueDto> CreateIssueAsync(HttpClient client, int projectId, CreateIssueRequest request)
    {
        var response = await client.PostAsJsonAsync(
            $"/api/projects/{projectId}/issues",
            request,
            JsonOptions);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<IssueDto>(JsonOptions))!;
    }
}
