using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TodoApp.Api.Contracts;
using TodoApp.Api.Entities;
using TodoApp.Api.Persistence;

namespace TodoApp.Api.Services;

/// <summary>
/// Project-scoped issue comment, mention validation, and moderation service.
/// </summary>
public sealed class IssueCommentService : IIssueCommentService
{
    private readonly TodoDbContext _dbContext;
    private readonly IProjectAuthorizationService _authorizationService;
    private readonly IIssueHistoryWriter _historyWriter;
    private readonly TimeProvider _timeProvider;

    public IssueCommentService(
        TodoDbContext dbContext,
        IProjectAuthorizationService authorizationService,
        IIssueHistoryWriter historyWriter,
        TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _authorizationService = authorizationService;
        _historyWriter = historyWriter;
        _timeProvider = timeProvider;
    }

    public async Task<ProjectOperationResult<IReadOnlyList<IssueCommentDto>>> GetCommentsAsync(
        int projectId,
        int issueId,
        string userId,
        CancellationToken cancellationToken = default)
    {
        var access = await _authorizationService.GetProjectAccessAsync(projectId, userId, cancellationToken);
        if (access is null)
        {
            return ProjectOperationResult<IReadOnlyList<IssueCommentDto>>.NotFound("Project not found.");
        }

        var issueExists = await _dbContext.Issues
            .AsNoTracking()
            .AnyAsync(i => i.Id == issueId && i.ProjectId == projectId, cancellationToken);

        if (!issueExists)
        {
            return ProjectOperationResult<IReadOnlyList<IssueCommentDto>>.NotFound("Issue not found.");
        }

        var comments = await _dbContext.IssueComments
            .AsNoTracking()
            .Include(c => c.AuthorUser)
            .Where(c => c.ProjectId == projectId && c.IssueId == issueId)
            .OrderBy(c => c.CreatedAtUtc)
            .ThenBy(c => c.Id)
            .ToListAsync(cancellationToken);

        var memberLookup = await LoadProjectMemberLookupAsync(projectId, cancellationToken);
        var dtos = comments.Select(c => ToDto(c, memberLookup)).ToList();

        return ProjectOperationResult<IReadOnlyList<IssueCommentDto>>.Ok(dtos);
    }

    public async Task<ProjectOperationResult<IssueCommentDto>> CreateCommentAsync(
        int projectId,
        int issueId,
        string userId,
        CreateIssueCommentRequest request,
        CancellationToken cancellationToken = default)
    {
        var access = await _authorizationService.GetProjectAccessAsync(projectId, userId, cancellationToken);
        if (access is null)
        {
            return ProjectOperationResult<IssueCommentDto>.NotFound("Project not found.");
        }

        if (!_authorizationService.HasRoleAtLeast(access.Role, ProjectRole.Member))
        {
            return ProjectOperationResult<IssueCommentDto>.Forbidden("Viewers cannot post comments.");
        }

        if (access.Status == ProjectStatus.Archived)
        {
            return ProjectOperationResult<IssueCommentDto>.Conflict("Cannot comment on issues in an archived project.");
        }

        var issue = await _dbContext.Issues
            .FirstOrDefaultAsync(i => i.Id == issueId && i.ProjectId == projectId, cancellationToken);

        if (issue is null)
        {
            return ProjectOperationResult<IssueCommentDto>.NotFound("Issue not found.");
        }

        var trimmedBody = request.Body?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedBody))
        {
            return ProjectOperationResult<IssueCommentDto>.ValidationError("Comment body cannot be empty.");
        }

        var memberLookup = await LoadProjectMemberLookupAsync(projectId, cancellationToken);
        var mentionValidation = ValidateMentions(request.MentionedUserIds, memberLookup);
        if (!mentionValidation.IsValid)
        {
            return ProjectOperationResult<IssueCommentDto>.ValidationError(mentionValidation.ErrorMessage!);
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var comment = new IssueComment
        {
            IssueId = issue.Id,
            ProjectId = projectId,
            AuthorUserId = userId,
            Body = trimmedBody,
            MentionedUserIdsJson = SerializeMentions(mentionValidation.MentionedIds),
            IsEdited = false,
            Version = 1,
            CreatedAtUtc = now,
            UpdatedAtUtc = null
        };

        _dbContext.IssueComments.Add(comment);
        _historyWriter.RecordAction(issue, userId, "CommentAdded", now);
        await _dbContext.SaveChangesAsync(cancellationToken);

        await _dbContext.Entry(comment).Reference(c => c.AuthorUser).LoadAsync(cancellationToken);

        return ProjectOperationResult<IssueCommentDto>.Ok(ToDto(comment, memberLookup));
    }

    public async Task<ProjectOperationResult<IssueCommentDto>> UpdateCommentAsync(
        int projectId,
        int issueId,
        int commentId,
        string userId,
        UpdateIssueCommentRequest request,
        CancellationToken cancellationToken = default)
    {
        var access = await _authorizationService.GetProjectAccessAsync(projectId, userId, cancellationToken);
        if (access is null)
        {
            return ProjectOperationResult<IssueCommentDto>.NotFound("Project not found.");
        }

        if (!_authorizationService.HasRoleAtLeast(access.Role, ProjectRole.Member))
        {
            return ProjectOperationResult<IssueCommentDto>.Forbidden("Viewers cannot edit comments.");
        }

        if (access.Status == ProjectStatus.Archived)
        {
            return ProjectOperationResult<IssueCommentDto>.Conflict("Cannot edit comments in an archived project.");
        }

        var comment = await _dbContext.IssueComments
            .Include(c => c.AuthorUser)
            .Include(c => c.Issue)
            .FirstOrDefaultAsync(
                c => c.Id == commentId && c.IssueId == issueId && c.ProjectId == projectId,
                cancellationToken);

        if (comment is null)
        {
            return ProjectOperationResult<IssueCommentDto>.NotFound("Comment not found.");
        }

        if (!string.Equals(comment.AuthorUserId, userId, StringComparison.Ordinal))
        {
            return ProjectOperationResult<IssueCommentDto>.Forbidden("You can only edit your own comments.");
        }

        if (request.Version.HasValue && request.Version.Value != comment.Version)
        {
            return ProjectOperationResult<IssueCommentDto>.Conflict("The comment was modified by another request.");
        }

        var trimmedBody = request.Body?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedBody))
        {
            return ProjectOperationResult<IssueCommentDto>.ValidationError("Comment body cannot be empty.");
        }

        var memberLookup = await LoadProjectMemberLookupAsync(projectId, cancellationToken);
        var mentionValidation = ValidateMentions(request.MentionedUserIds, memberLookup);
        if (!mentionValidation.IsValid)
        {
            return ProjectOperationResult<IssueCommentDto>.ValidationError(mentionValidation.ErrorMessage!);
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        comment.Body = trimmedBody;
        comment.MentionedUserIdsJson = SerializeMentions(mentionValidation.MentionedIds);
        comment.IsEdited = true;
        comment.Version += 1;
        comment.UpdatedAtUtc = now;

        _historyWriter.RecordAction(comment.Issue, userId, "CommentEdited", now);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return ProjectOperationResult<IssueCommentDto>.Ok(ToDto(comment, memberLookup));
    }

    public async Task<ProjectOperationResult<bool>> DeleteCommentAsync(
        int projectId,
        int issueId,
        int commentId,
        string userId,
        CancellationToken cancellationToken = default)
    {
        var access = await _authorizationService.GetProjectAccessAsync(projectId, userId, cancellationToken);
        if (access is null)
        {
            return ProjectOperationResult<bool>.NotFound("Project not found.");
        }

        if (!_authorizationService.HasRoleAtLeast(access.Role, ProjectRole.Member))
        {
            return ProjectOperationResult<bool>.Forbidden("Viewers cannot delete comments.");
        }

        if (access.Status == ProjectStatus.Archived)
        {
            return ProjectOperationResult<bool>.Conflict("Cannot delete comments in an archived project.");
        }

        var comment = await _dbContext.IssueComments
            .Include(c => c.Issue)
            .FirstOrDefaultAsync(
                c => c.Id == commentId && c.IssueId == issueId && c.ProjectId == projectId,
                cancellationToken);

        if (comment is null)
        {
            return ProjectOperationResult<bool>.NotFound("Comment not found.");
        }

        var isAuthor = string.Equals(comment.AuthorUserId, userId, StringComparison.Ordinal);
        var isModerator = _authorizationService.HasRoleAtLeast(access.Role, ProjectRole.Admin);

        if (!isAuthor && !isModerator)
        {
            return ProjectOperationResult<bool>.Forbidden("You can only delete your own comments unless you are a project Admin or Owner.");
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        _historyWriter.RecordAction(comment.Issue, userId, "CommentDeleted", now);
        _dbContext.IssueComments.Remove(comment);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return ProjectOperationResult<bool>.Ok(true);
    }

    private async Task<Dictionary<string, IssueCommentMentionDto>> LoadProjectMemberLookupAsync(
        int projectId,
        CancellationToken cancellationToken)
    {
        var members = await _dbContext.ProjectMembers
            .AsNoTracking()
            .Include(m => m.User)
            .Where(m => m.ProjectId == projectId)
            .Select(m => new IssueCommentMentionDto(
                m.UserId,
                m.User.DisplayName ?? m.User.Email ?? m.UserId,
                m.User.Email ?? string.Empty))
            .ToListAsync(cancellationToken);

        return members.ToDictionary(m => m.UserId, StringComparer.Ordinal);
    }

    private static (bool IsValid, IReadOnlyList<string> MentionedIds, string? ErrorMessage) ValidateMentions(
        IReadOnlyList<string>? requestedIds,
        IReadOnlyDictionary<string, IssueCommentMentionDto> memberLookup)
    {
        if (requestedIds is null || requestedIds.Count == 0)
        {
            return (true, Array.Empty<string>(), null);
        }

        var normalizedIds = requestedIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();

        foreach (var mentionedId in normalizedIds)
        {
            if (!memberLookup.ContainsKey(mentionedId))
            {
                return (false, Array.Empty<string>(), $"Mentioned user '{mentionedId}' is not an active member of this project.");
            }
        }

        return (true, normalizedIds, null);
    }

    private static string? SerializeMentions(IReadOnlyList<string> mentionedIds)
    {
        return mentionedIds.Count == 0 ? null : JsonSerializer.Serialize(mentionedIds);
    }

    private static IReadOnlyList<IssueCommentMentionDto> DeserializeMentions(
        string? json,
        IReadOnlyDictionary<string, IssueCommentMentionDto> memberLookup)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return Array.Empty<IssueCommentMentionDto>();
        }

        var ids = JsonSerializer.Deserialize<List<string>>(json) ?? new List<string>();
        var result = new List<IssueCommentMentionDto>(ids.Count);
        foreach (var id in ids)
        {
            if (memberLookup.TryGetValue(id, out var member))
            {
                result.Add(member);
            }
        }

        return result;
    }

    private static IssueCommentDto ToDto(
        IssueComment comment,
        IReadOnlyDictionary<string, IssueCommentMentionDto> memberLookup)
    {
        var authorDisplayName = comment.AuthorUser?.DisplayName
            ?? comment.AuthorUser?.Email
            ?? comment.AuthorUserId;

        return new IssueCommentDto(
            comment.Id,
            comment.IssueId,
            comment.ProjectId,
            comment.AuthorUserId,
            authorDisplayName,
            comment.Body,
            DeserializeMentions(comment.MentionedUserIdsJson, memberLookup),
            comment.IsEdited,
            comment.Version,
            comment.CreatedAtUtc,
            comment.UpdatedAtUtc);
    }
}
