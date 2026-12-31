using CivicPulse.Application.Common.Exceptions;
using CivicPulse.Application.Common.Interfaces;
using CivicPulse.Application.Common.Mapping;
using CivicPulse.Application.Common.Messaging;
using CivicPulse.Application.Common.Models;
using CivicPulse.Application.Common.Security;
using CivicPulse.Application.Dtos;
using CivicPulse.Domain.Entities;
using CivicPulse.Domain.Enums;
using CivicPulse.Domain.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CivicPulse.Application.Features.Assignments;

public sealed class GetAssignmentsQueryHandler(
    IAppDbContext db,
    IssueViewerProvider viewerProvider) : IRequestHandler<GetAssignmentsQuery, PagedResult<AssignmentDto>>
{
    public async Task<PagedResult<AssignmentDto>> Handle(GetAssignmentsQuery request, CancellationToken cancellationToken)
    {
        var viewer = await viewerProvider.GetAsync(cancellationToken);

        var query = db.Assignments.AsNoTracking();

        query = viewer.Role switch
        {
            AppRoles.Admin => query,
            AppRoles.DepartmentManager => viewer.DepartmentId is null
                ? query.Where(assignment => false)
                : query.Where(assignment => assignment.DepartmentId == viewer.DepartmentId),
            AppRoles.Staff => query.Where(assignment => assignment.AssignedToId == viewer.UserId),
            _ => throw new ForbiddenException("You do not have permission to view assignments.")
        };

        if (request.IssueId is { } issueId)
        {
            query = query.Where(assignment => assignment.IssueId == issueId);
        }

        if (request.DepartmentId is { } departmentId)
        {
            query = query.Where(assignment => assignment.DepartmentId == departmentId);
        }

        if (request.AssignedToId is { } assignedToId && viewer.Role is AppRoles.Admin or AppRoles.DepartmentManager)
        {
            query = query.Where(assignment => assignment.AssignedToId == assignedToId);
        }

        if (request.ActiveOnly is { } activeOnly)
        {
            query = query.Where(assignment => assignment.IsActive == activeOnly);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var page = request.NormalizedPage;
        var pageSize = request.NormalizedPageSize;

        var items = await query
            .OrderByDescending(assignment => assignment.IsActive)
            .ThenByDescending(assignment => assignment.AssignedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(MappingExtensions.AssignmentProjection)
            .ToListAsync(cancellationToken);

        return PagedResult<AssignmentDto>.Create(items, page, pageSize, totalCount);
    }
}

public sealed class GetStaffQueryHandler(
    IAppDbContext db,
    UserManager<ApplicationUser> userManager,
    IssueViewerProvider viewerProvider) : IRequestHandler<GetStaffQuery, IReadOnlyList<AssignmentCandidateDto>>
{
    private static readonly IssueStatus[] ActiveWorkStatuses =
    [
        IssueStatus.Assigned,
        IssueStatus.InProgress,
        IssueStatus.Reopened
    ];

    public async Task<IReadOnlyList<AssignmentCandidateDto>> Handle(GetStaffQuery request, CancellationToken cancellationToken)
    {
        var viewer = await viewerProvider.GetAsync(cancellationToken);
        if (viewer.Role is not (AppRoles.Admin or AppRoles.DepartmentManager))
        {
            throw new ForbiddenException("You do not have permission to view staff assignment candidates.");
        }

        var staff = (await userManager.GetUsersInRoleAsync(AppRoles.Staff)).ToList();

        if (viewer.Role == AppRoles.DepartmentManager)
        {
            staff = staff.Where(user => user.DepartmentId == viewer.DepartmentId).ToList();
        }

        if (request.DepartmentId is { } departmentId)
        {
            staff = staff.Where(user => user.DepartmentId == departmentId).ToList();
        }

        var staffIds = staff.Select(user => user.Id).ToList();
        var departmentIds = staff.Where(user => user.DepartmentId is not null).Select(user => user.DepartmentId!.Value).Distinct().ToList();

        var departmentNames = await db.Departments
            .AsNoTracking()
            .Where(department => departmentIds.Contains(department.Id))
            .ToDictionaryAsync(department => department.Id, department => department.Name, cancellationToken);

        var workload = await db.Issues
            .AsNoTracking()
            .Where(issue => issue.AssignedToId != null && staffIds.Contains(issue.AssignedToId.Value) && ActiveWorkStatuses.Contains(issue.Status))
            .GroupBy(issue => issue.AssignedToId!.Value)
            .Select(group => new { StaffId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.StaffId, item => item.Count, cancellationToken);

        return staff
            .OrderBy(user => user.FirstName)
            .ThenBy(user => user.LastName)
            .Select(user => new AssignmentCandidateDto(
                user.Id,
                user.FullName,
                user.Email ?? string.Empty,
                user.DepartmentId,
                user.DepartmentId is { } id && departmentNames.TryGetValue(id, out var name) ? name : null,
                user.IsActive,
                user.IsActive && workload.TryGetValue(user.Id, out var count) ? count : 0))
            .ToList();
    }
}
