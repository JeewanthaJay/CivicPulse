using CivicPulse.Application.Common.Exceptions;
using CivicPulse.Application.Common.Interfaces;
using CivicPulse.Application.Common.Mapping;
using CivicPulse.Application.Common.Messaging;
using CivicPulse.Application.Common.Models;
using CivicPulse.Application.Common.Security;
using CivicPulse.Application.Common.Services;
using CivicPulse.Application.Dtos;
using CivicPulse.Domain.Entities;
using CivicPulse.Domain.Enums;
using CivicPulse.Domain.Security;
using CivicPulse.Domain.ValueObjects;
using CivicPulse.Domain.Workflows;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CivicPulse.Application.Features.Issues;

public sealed record GetIssueByIdQuery(Guid IssueId) : IQuery<IssueDetailDto>;

public sealed class GetIssueByIdQueryHandler(
    IAppDbContext db,
    IssueViewerProvider viewerProvider,
    ISettingsService settings,
    TimeProvider clock) : IRequestHandler<GetIssueByIdQuery, IssueDetailDto>
{
    public async Task<IssueDetailDto> Handle(GetIssueByIdQuery request, CancellationToken cancellationToken)
    {
        var viewer = await viewerProvider.GetAsync(cancellationToken);

        var issue = await db.Issues
            .AsNoTracking()
            .WithDetails()
            .FirstOrDefaultAsync(candidate => candidate.Id == request.IssueId, cancellationToken)
            ?? throw new NotFoundException("Issue", request.IssueId);

        if (!IssueAccessPolicy.CanView(issue, viewer))
        {
            throw new ForbiddenException("You do not have permission to view this issue.");
        }

        var policy = await settings.GetIssuePolicySettingsAsync(cancellationToken);
        return issue.ToDetailDto(viewer, clock.GetUtcNow().UtcDateTime, policy.ReopenWindowDays);
    }
}

public sealed class GetIssuesQueryHandler(
    IAppDbContext db,
    IssueViewerProvider viewerProvider) : IRequestHandler<GetIssuesQuery, PagedResult<IssueSummaryDto>>
{
    public async Task<PagedResult<IssueSummaryDto>> Handle(GetIssuesQuery request, CancellationToken cancellationToken)
    {
        var viewer = await viewerProvider.GetAsync(cancellationToken);
        var query = ApplyScope(db.Issues.AsNoTracking(), viewer);

        if (request.Status is { } status)
        {
            query = query.Where(issue => issue.Status == status);
        }

        if (request.CategoryId is { } categoryId)
        {
            query = query.Where(issue => issue.CategoryId == categoryId);
        }

        if (request.Priority is { } priority)
        {
            query = query.Where(issue => issue.Priority == priority);
        }

        if (request.DepartmentId is { } departmentId)
        {
            query = query.Where(issue => issue.DepartmentId == departmentId);
        }

        if (request.AssignedToId is { } assignedToId && viewer.Role is AppRoles.Admin or AppRoles.DepartmentManager)
        {
            query = query.Where(issue => issue.AssignedToId == assignedToId);
        }

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLowerInvariant();
            query = query.Where(issue =>
                issue.Title.ToLower().Contains(term)
                || issue.ReferenceNumber.ToLower().Contains(term)
                || issue.Address.ToLower().Contains(term));
        }

        if (request.From is { } from)
        {
            query = query.Where(issue => issue.CreatedAt >= from);
        }

        if (request.To is { } to)
        {
            query = query.Where(issue => issue.CreatedAt <= to);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var page = request.NormalizedPage;
        var pageSize = request.NormalizedPageSize;

        var items = await ApplySorting(query, request)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(MappingExtensions.IssueSummaryProjection)
            .ToListAsync(cancellationToken);

        return PagedResult<IssueSummaryDto>.Create(items, page, pageSize, totalCount);
    }

    private static IQueryable<Issue> ApplyScope(IQueryable<Issue> query, IssueViewer viewer) => viewer.Role switch
    {
        AppRoles.Admin => query,
        AppRoles.DepartmentManager => viewer.DepartmentId is null
            ? query.Where(issue => issue.DepartmentId == null)
            : query.Where(issue => issue.DepartmentId == viewer.DepartmentId || issue.DepartmentId == null),
        AppRoles.Staff => query.Where(issue => issue.AssignedToId == viewer.UserId),
        _ => query.Where(issue => issue.ReporterId == viewer.UserId)
    };

    private static IQueryable<Issue> ApplySorting(IQueryable<Issue> query, GetIssuesQuery request)
    {
        var sortBy = request.SortBy?.Trim().ToLowerInvariant();
        var descending = string.IsNullOrWhiteSpace(request.SortDirection)
            ? sortBy is null or "createdat" or "created"
            : request.SortDescending;

        return sortBy switch
        {
            "updatedat" or "updated" => descending
                ? query.OrderByDescending(issue => issue.UpdatedAt).ThenByDescending(issue => issue.Id)
                : query.OrderBy(issue => issue.UpdatedAt).ThenBy(issue => issue.Id),
            "priority" => descending
                ? query.OrderByDescending(issue => issue.Priority).ThenByDescending(issue => issue.CreatedAt)
                : query.OrderBy(issue => issue.Priority).ThenByDescending(issue => issue.CreatedAt),
            "status" => descending
                ? query.OrderByDescending(issue => issue.Status).ThenByDescending(issue => issue.CreatedAt)
                : query.OrderBy(issue => issue.Status).ThenByDescending(issue => issue.CreatedAt),
            "reference" or "referencenumber" => descending
                ? query.OrderByDescending(issue => issue.ReferenceNumber)
                : query.OrderBy(issue => issue.ReferenceNumber),
            "title" => descending
                ? query.OrderByDescending(issue => issue.Title).ThenBy(issue => issue.Id)
                : query.OrderBy(issue => issue.Title).ThenBy(issue => issue.Id),
            _ => descending
                ? query.OrderByDescending(issue => issue.CreatedAt).ThenByDescending(issue => issue.Id)
                : query.OrderBy(issue => issue.CreatedAt).ThenBy(issue => issue.Id)
        };
    }
}

public sealed record GetIssueHistoryQuery(Guid IssueId) : IQuery<IReadOnlyList<IssueHistoryDto>>;

public sealed class GetIssueHistoryQueryHandler(
    IAppDbContext db,
    IssueViewerProvider viewerProvider) : IRequestHandler<GetIssueHistoryQuery, IReadOnlyList<IssueHistoryDto>>
{
    public async Task<IReadOnlyList<IssueHistoryDto>> Handle(GetIssueHistoryQuery request, CancellationToken cancellationToken)
    {
        var viewer = await viewerProvider.GetAsync(cancellationToken);
        var issue = await db.Issues.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == request.IssueId, cancellationToken)
                    ?? throw new NotFoundException("Issue", request.IssueId);

        if (!IssueAccessPolicy.CanView(issue, viewer))
        {
            throw new ForbiddenException("You do not have permission to view this issue.");
        }

        var history = await db.StatusHistory
            .AsNoTracking()
            .Include(entry => entry.ChangedBy)
            .Where(entry => entry.IssueId == request.IssueId)
            .OrderBy(entry => entry.ChangedAt)
            .ToListAsync(cancellationToken);

        return history.Select(entry => entry.ToDto()).ToList();
    }
}

public sealed record GetIssueCommentsQuery(Guid IssueId) : IQuery<IReadOnlyList<IssueCommentDto>>;

public sealed class GetIssueCommentsQueryHandler(
    IAppDbContext db,
    IssueViewerProvider viewerProvider,
    UserManager<ApplicationUser> userManager) : IRequestHandler<GetIssueCommentsQuery, IReadOnlyList<IssueCommentDto>>
{
    public async Task<IReadOnlyList<IssueCommentDto>> Handle(GetIssueCommentsQuery request, CancellationToken cancellationToken)
    {
        var viewer = await viewerProvider.GetAsync(cancellationToken);
        var issue = await db.Issues.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == request.IssueId, cancellationToken)
                    ?? throw new NotFoundException("Issue", request.IssueId);

        if (!IssueAccessPolicy.CanView(issue, viewer))
        {
            throw new ForbiddenException("You do not have permission to view this issue.");
        }

        var canViewInternal = IssueAccessPolicy.CanViewInternalNotes(issue, viewer);

        var comments = await db.Comments
            .AsNoTracking()
            .Include(comment => comment.Author)
            .Where(comment => comment.IssueId == request.IssueId && (canViewInternal || !comment.IsInternal))
            .OrderBy(comment => comment.CreatedAt)
            .ToListAsync(cancellationToken);

        var roleCache = new Dictionary<Guid, string>();
        foreach (var authorId in comments.Select(comment => comment.AuthorId).Distinct())
        {
            var author = comments.First(comment => comment.AuthorId == authorId).Author;
            var roles = author is null ? [] : await userManager.GetRolesAsync(author);
            roleCache[authorId] = MappingExtensions.PrimaryRole(roles);
        }

        return comments.Select(comment => comment.ToDto(roleCache[comment.AuthorId])).ToList();
    }
}

public sealed class GetIssueMapQueryHandler(
    IAppDbContext db,
    IssueViewerProvider viewerProvider) : IRequestHandler<GetIssueMapQuery, IssueMapDto>
{
    private const int PrivacyDecimals = 3; // ~110 m: enough for a community map, not enough to identify a household.
    private const int DensityCellDecimals = 2; // ~1.1 km grid cells for density visualisation.
    private const int MaxPoints = 5000;

    public async Task<IssueMapDto> Handle(GetIssueMapQuery request, CancellationToken cancellationToken)
    {
        // Any authenticated user may view the community map; only rounded coordinates are ever projected.
        await viewerProvider.GetAsync(cancellationToken);

        var query = db.Issues.AsNoTracking().Where(issue => issue.Status != IssueStatus.Rejected);

        if (request.CategoryId is { } categoryId)
        {
            query = query.Where(issue => issue.CategoryId == categoryId);
        }

        if (request.Status is { } status)
        {
            query = query.Where(issue => issue.Status == status);
        }

        if (request.From is { } from)
        {
            query = query.Where(issue => issue.CreatedAt >= from);
        }

        if (request.To is { } to)
        {
            query = query.Where(issue => issue.CreatedAt <= to);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var rawPoints = await query
            .OrderByDescending(issue => issue.CreatedAt)
            .Take(MaxPoints)
            .Select(issue => new
            {
                issue.Id,
                issue.ReferenceNumber,
                issue.Title,
                issue.CategoryId,
                CategoryName = issue.Category!.Name,
                issue.Status,
                issue.Priority,
                issue.Latitude,
                issue.Longitude,
                issue.CreatedAt
            })
            .ToListAsync(cancellationToken);

        var points = rawPoints
            .Select(point =>
            {
                var rounded = new GeoCoordinate(point.Latitude, point.Longitude).Round(PrivacyDecimals);
                return new IssueMapPointDto(
                    point.Id,
                    point.ReferenceNumber,
                    point.Title,
                    point.CategoryId,
                    point.CategoryName,
                    point.Status,
                    point.Priority,
                    rounded.Latitude,
                    rounded.Longitude,
                    point.CreatedAt);
            })
            .ToList();

        var densityCells = points
            .GroupBy(point => (Latitude: Math.Round(point.Latitude, DensityCellDecimals), Longitude: Math.Round(point.Longitude, DensityCellDecimals)))
            .Select(group => new MapDensityCellDto(group.Key.Latitude, group.Key.Longitude, group.Count()))
            .OrderByDescending(cell => cell.Count)
            .ToList();

        return new IssueMapDto(points, densityCells, totalCount);
    }
}

public sealed class CheckDuplicatesCommandHandler(
    IAppDbContext db,
    ICurrentUser currentUser,
    DuplicateDetectionService duplicateDetection,
    TimeProvider clock) : IRequestHandler<CheckDuplicatesRequest, IReadOnlyList<DuplicateCandidateDto>>
{
    public async Task<IReadOnlyList<DuplicateCandidateDto>> Handle(CheckDuplicatesRequest request, CancellationToken cancellationToken)
    {
        _ = currentUser.RequireUserId();

        var categoryExists = await db.Categories.AnyAsync(category => category.Id == request.CategoryId && category.IsActive, cancellationToken);
        if (!categoryExists)
        {
            throw new BadRequestException("The selected category does not exist or is no longer active.");
        }

        return await duplicateDetection.FindCandidatesAsync(
            request.CategoryId,
            new GeoCoordinate(request.Latitude, request.Longitude),
            request.Title,
            request.Description,
            excludeIssueId: null,
            clock.GetUtcNow().UtcDateTime,
            cancellationToken);
    }
}

public sealed record GetIssueDuplicatesQuery(Guid IssueId) : IQuery<IReadOnlyList<DuplicateCandidateDto>>;

public sealed class GetIssueDuplicatesQueryHandler(
    IAppDbContext db,
    IssueViewerProvider viewerProvider,
    DuplicateDetectionService duplicateDetection,
    TimeProvider clock) : IRequestHandler<GetIssueDuplicatesQuery, IReadOnlyList<DuplicateCandidateDto>>
{
    public async Task<IReadOnlyList<DuplicateCandidateDto>> Handle(GetIssueDuplicatesQuery request, CancellationToken cancellationToken)
    {
        var viewer = await viewerProvider.GetAsync(cancellationToken);
        var issue = await db.Issues.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == request.IssueId, cancellationToken)
                    ?? throw new NotFoundException("Issue", request.IssueId);

        if (!IssueAccessPolicy.CanViewDuplicates(issue, viewer))
        {
            throw new ForbiddenException("You do not have permission to view possible duplicates for this issue.");
        }

        return await duplicateDetection.FindCandidatesAsync(
            issue.CategoryId,
            new GeoCoordinate(issue.Latitude, issue.Longitude),
            issue.Title,
            issue.Description,
            excludeIssueId: issue.Id,
            clock.GetUtcNow().UtcDateTime,
            cancellationToken);
    }
}
