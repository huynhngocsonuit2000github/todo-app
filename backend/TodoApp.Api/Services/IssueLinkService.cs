using System.Data;
using Microsoft.EntityFrameworkCore;
using TodoApp.Api.Contracts;
using TodoApp.Api.Entities;
using TodoApp.Api.Persistence;

namespace TodoApp.Api.Services;

/// <summary>
/// Default implementation of <see cref="IIssueLinkService"/> enforcing same-project validation,
/// canonical relationship normalization, transactional blocking cycle detection, and audit history.
/// </summary>
public sealed class IssueLinkService : IIssueLinkService
{
    private readonly TodoDbContext _dbContext;
    private readonly IProjectAuthorizationService _authorizationService;
    private readonly IIssueHistoryWriter _historyWriter;
    private readonly TimeProvider _timeProvider;

    public IssueLinkService(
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

    public async Task<ProjectOperationResult<IReadOnlyList<IssueLinkDto>>> GetIssueLinksAsync(
        int projectId,
        int issueId,
        string userId,
        CancellationToken cancellationToken = default)
    {
        var access = await _authorizationService.GetProjectAccessAsync(projectId, userId, cancellationToken);
        if (access is null)
        {
            return ProjectOperationResult<IReadOnlyList<IssueLinkDto>>.NotFound();
        }

        var issueExists = await _dbContext.Issues
            .AsNoTracking()
            .AnyAsync(i => i.ProjectId == projectId && i.Id == issueId, cancellationToken);

        if (!issueExists)
        {
            return ProjectOperationResult<IReadOnlyList<IssueLinkDto>>.NotFound();
        }

        var links = await _dbContext.IssueLinks
            .AsNoTracking()
            .Include(l => l.SourceIssue)
            .Include(l => l.TargetIssue)
            .Where(l => l.ProjectId == projectId && (l.SourceIssueId == issueId || l.TargetIssueId == issueId))
            .OrderBy(l => l.CreatedAtUtc)
            .ThenBy(l => l.Id)
            .ToListAsync(cancellationToken);

        var dtos = links.Select(l => MapToDto(l, issueId)).ToList();
        return ProjectOperationResult<IReadOnlyList<IssueLinkDto>>.Ok(dtos);
    }

    public async Task<ProjectOperationResult<IssueLinkDto>> CreateIssueLinkAsync(
        int projectId,
        int issueId,
        string userId,
        CreateIssueLinkRequest request,
        CancellationToken cancellationToken = default)
    {
        var access = await _authorizationService.GetProjectAccessAsync(projectId, userId, cancellationToken);
        if (access is null)
        {
            return ProjectOperationResult<IssueLinkDto>.NotFound();
        }

        if (access.Status != ProjectStatus.Active)
        {
            return ProjectOperationResult<IssueLinkDto>.Conflict("Archived projects are read-only.");
        }

        if (!_authorizationService.HasRoleAtLeast(access.Role, ProjectRole.Member))
        {
            return ProjectOperationResult<IssueLinkDto>.Forbidden("Only project owners, admins, and members can manage issue links.");
        }

        if (issueId == request.TargetIssueId)
        {
            return ProjectOperationResult<IssueLinkDto>.ValidationError("An issue cannot be linked to itself.");
        }

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var issues = await _dbContext.Issues
            .Where(i => i.ProjectId == projectId && (i.Id == issueId || i.Id == request.TargetIssueId))
            .ToListAsync(cancellationToken);

        var sourceIssue = issues.FirstOrDefault(i => i.Id == issueId);
        var targetIssue = issues.FirstOrDefault(i => i.Id == request.TargetIssueId);

        if (sourceIssue is null || targetIssue is null)
        {
            return ProjectOperationResult<IssueLinkDto>.NotFound("One or both issues were not found in this project.");
        }

        if (sourceIssue.IsArchived || targetIssue.IsArchived)
        {
            return ProjectOperationResult<IssueLinkDto>.Conflict("Archived issues cannot be linked.");
        }

        var (normalizedSourceId, normalizedTargetId, normalizedType) = NormalizeLink(issueId, request.TargetIssueId, request.LinkType);

        var duplicateExists = await _dbContext.IssueLinks
            .AnyAsync(
                l => l.ProjectId == projectId
                    && l.SourceIssueId == normalizedSourceId
                    && l.TargetIssueId == normalizedTargetId
                    && l.LinkType == normalizedType,
                cancellationToken);

        if (duplicateExists)
        {
            return ProjectOperationResult<IssueLinkDto>.Conflict("This issue link already exists.");
        }

        if (normalizedType == IssueLinkType.Blocks)
        {
            var createsCycle = await CreatesBlockingCycleAsync(projectId, normalizedSourceId, normalizedTargetId, cancellationToken);
            if (createsCycle)
            {
                return ProjectOperationResult<IssueLinkDto>.Conflict("Adding this blocking link would create a dependency cycle.");
            }
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var link = new IssueLink
        {
            ProjectId = projectId,
            SourceIssueId = normalizedSourceId,
            TargetIssueId = normalizedTargetId,
            LinkType = normalizedType,
            CreatedByUserId = userId,
            CreatedAtUtc = now
        };

        _dbContext.IssueLinks.Add(link);

        _historyWriter.RecordFieldChange(
            sourceIssue,
            userId,
            "Linked",
            "Link",
            null,
            $"{request.LinkType}:{targetIssue.Key}",
            now);

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            return ProjectOperationResult<IssueLinkDto>.Conflict("This issue link already exists or conflicts with a concurrent update.");
        }

        link.SourceIssue = normalizedSourceId == sourceIssue.Id ? sourceIssue : targetIssue;
        link.TargetIssue = normalizedTargetId == targetIssue.Id ? targetIssue : sourceIssue;

        return ProjectOperationResult<IssueLinkDto>.Ok(MapToDto(link, issueId));
    }

    public async Task<ProjectOperationResult<bool>> DeleteIssueLinkAsync(
        int projectId,
        int issueId,
        int linkId,
        string userId,
        CancellationToken cancellationToken = default)
    {
        var access = await _authorizationService.GetProjectAccessAsync(projectId, userId, cancellationToken);
        if (access is null)
        {
            return ProjectOperationResult<bool>.NotFound();
        }

        if (access.Status != ProjectStatus.Active)
        {
            return ProjectOperationResult<bool>.Conflict("Archived projects are read-only.");
        }

        if (!_authorizationService.HasRoleAtLeast(access.Role, ProjectRole.Member))
        {
            return ProjectOperationResult<bool>.Forbidden("Only project owners, admins, and members can manage issue links.");
        }

        var link = await _dbContext.IssueLinks
            .Include(l => l.SourceIssue)
            .Include(l => l.TargetIssue)
            .FirstOrDefaultAsync(
                l => l.Id == linkId && l.ProjectId == projectId && (l.SourceIssueId == issueId || l.TargetIssueId == issueId),
                cancellationToken);

        if (link is null)
        {
            return ProjectOperationResult<bool>.NotFound();
        }

        var currentIssue = link.SourceIssueId == issueId ? link.SourceIssue : link.TargetIssue;
        var linkedIssue = link.SourceIssueId == issueId ? link.TargetIssue : link.SourceIssue;
        var relation = ResolveRelationForIssue(link, issueId);
        var now = _timeProvider.GetUtcNow().UtcDateTime;

        _dbContext.IssueLinks.Remove(link);
        _historyWriter.RecordFieldChange(
            currentIssue,
            userId,
            "Unlinked",
            "Link",
            $"{relation}:{linkedIssue.Key}",
            null,
            now);

        await _dbContext.SaveChangesAsync(cancellationToken);
        return ProjectOperationResult<bool>.Ok(true);
    }

    private static (int SourceId, int TargetId, IssueLinkType LinkType) NormalizeLink(
        int issueId,
        int targetIssueId,
        IssueLinkType linkType)
    {
        return linkType switch
        {
            IssueLinkType.Blocks => (issueId, targetIssueId, IssueLinkType.Blocks),
            IssueLinkType.IsBlockedBy => (targetIssueId, issueId, IssueLinkType.Blocks),
            IssueLinkType.RelatesTo => (Math.Min(issueId, targetIssueId), Math.Max(issueId, targetIssueId), IssueLinkType.RelatesTo),
            _ => throw new ArgumentOutOfRangeException(nameof(linkType), linkType, "Unsupported issue link type.")
        };
    }

    private async Task<bool> CreatesBlockingCycleAsync(
        int projectId,
        int blockerId,
        int blockedId,
        CancellationToken cancellationToken)
    {
        var edges = await _dbContext.IssueLinks
            .AsNoTracking()
            .Where(l => l.ProjectId == projectId && l.LinkType == IssueLinkType.Blocks)
            .Select(l => new { l.SourceIssueId, l.TargetIssueId })
            .ToListAsync(cancellationToken);

        var adjacency = new Dictionary<int, List<int>>();
        foreach (var edge in edges)
        {
            if (!adjacency.TryGetValue(edge.SourceIssueId, out var targets))
            {
                targets = new List<int>();
                adjacency[edge.SourceIssueId] = targets;
            }
            targets.Add(edge.TargetIssueId);
        }

        var visited = new HashSet<int> { blockedId };
        var queue = new Queue<int>();
        queue.Enqueue(blockedId);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (current == blockerId)
            {
                return true;
            }

            if (!adjacency.TryGetValue(current, out var nextNodes))
            {
                continue;
            }

            foreach (var next in nextNodes)
            {
                if (visited.Add(next))
                {
                    queue.Enqueue(next);
                }
            }
        }

        return false;
    }

    private static IssueLinkType ResolveRelationForIssue(IssueLink link, int issueId)
    {
        if (link.LinkType == IssueLinkType.RelatesTo)
        {
            return IssueLinkType.RelatesTo;
        }

        return link.SourceIssueId == issueId ? IssueLinkType.Blocks : IssueLinkType.IsBlockedBy;
    }

    private static IssueLinkDto MapToDto(IssueLink link, int perspectiveIssueId)
    {
        var relation = ResolveRelationForIssue(link, perspectiveIssueId);
        var linkedIssue = link.SourceIssueId == perspectiveIssueId ? link.TargetIssue : link.SourceIssue;
        var isUnfinishedBlocker = relation == IssueLinkType.IsBlockedBy
            && linkedIssue.Status != IssueStatus.Done
            && !linkedIssue.IsArchived;

        return new IssueLinkDto(
            link.Id,
            link.ProjectId,
            link.SourceIssueId,
            link.TargetIssueId,
            relation,
            linkedIssue.Id,
            linkedIssue.Key,
            linkedIssue.Title,
            linkedIssue.Status,
            linkedIssue.Type,
            isUnfinishedBlocker,
            link.CreatedAtUtc);
    }
}
