using CivicPulse.Application.Common.Exceptions;
using CivicPulse.Application.Common.Interfaces;
using CivicPulse.Application.Common.Mapping;
using CivicPulse.Application.Common.Messaging;
using CivicPulse.Application.Common.Security;
using CivicPulse.Application.Dtos;
using CivicPulse.Domain.Entities;
using CivicPulse.Domain.Enums;
using CivicPulse.Domain.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CivicPulse.Application.Features.Dashboards;

internal static class DashboardAggregations
{
    public static readonly IssueStatus[] OpenStatuses =
    [
        IssueStatus.Submitted,
        IssueStatus.UnderReview,
        IssueStatus.Approved,
        IssueStatus.Assigned,
        IssueStatus.InProgress,
        IssueStatus.Reopened
    ];

    public static async Task<List<MonthlyTrendDto>> BuildMonthlyTrendAsync(IQueryable<Issue> query, DateTime nowUtc, CancellationToken cancellationToken)
    {
        var dates = await query
            .AsNoTracking()
            .Select(issue => new IssueDates(issue.CreatedAt, issue.ResolvedAt))
            .ToListAsync(cancellationToken);

        return BuildMonthlyTrend(dates, nowUtc);
    }

    public static List<MonthlyTrendDto> BuildMonthlyTrend(IEnumerable<IssueDates> dates, DateTime nowUtc, int months = 12)
    {
        var list = dates as ICollection<IssueDates> ?? dates.ToList();
        var firstMonth = new DateTime(nowUtc.Year, nowUtc.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(-(months - 1));

        return Enumerable.Range(0, months)
            .Select(offset =>
            {
                var month = firstMonth.AddMonths(offset);
                var reported = list.Count(item => item.CreatedAt.Year == month.Year && item.CreatedAt.Month == month.Month);
                var resolved = list.Count(item => item.ResolvedAt is { } resolvedAt && resolvedAt.Year == month.Year && resolvedAt.Month == month.Month);
                return new MonthlyTrendDto(month.Year, month.Month, reported, resolved);
            })
            .ToList();
    }

    public static double? AverageResolutionHours(IEnumerable<IssueDates> dates)
    {
        var resolved = dates.Where(item => item.ResolvedAt is not null).Select(item => (item.ResolvedAt!.Value - item.CreatedAt).TotalHours).ToList();
        return resolved.Count == 0 ? null : Math.Round(resolved.Average(), 1);
    }

    public static List<StatusCountDto> ToStatusBreakdown(IEnumerable<StatusCount> counts)
    {
        var lookup = counts.GroupBy(item => item.Status).ToDictionary(group => group.Key, group => group.Sum(item => item.Count));
        return Enum.GetValues<IssueStatus>()
            .OrderBy(status => (int)status)
            .Select(status => new StatusCountDto(status, lookup.GetValueOrDefault(status)))
            .ToList();
    }

    public sealed record IssueDates(DateTime CreatedAt, DateTime? ResolvedAt);

    public sealed record StatusCount(IssueStatus Status, int Count);
}

public sealed record GetCitizenDashboardQuery : IQuery<CitizenDashboardDto>;

public sealed class GetCitizenDashboardQueryHandler(
    IAppDbContext db,
    IssueViewerProvider viewerProvider,
    TimeProvider clock) : IRequestHandler<GetCitizenDashboardQuery, CitizenDashboardDto>
{
    public async Task<CitizenDashboardDto> Handle(GetCitizenDashboardQuery request, CancellationToken cancellationToken)
    {
        var viewer = await viewerProvider.GetAsync(cancellationToken);
        var now = clock.GetUtcNow().UtcDateTime;

        var myIssues = db.Issues.AsNoTracking().Where(issue => issue.ReporterId == viewer.UserId);

        var statusCounts = await myIssues
            .GroupBy(issue => issue.Status)
            .Select(group => new DashboardAggregations.StatusCount(group.Key, group.Count()))
            .ToListAsync(cancellationToken);

        var breakdown = DashboardAggregations.ToStatusBreakdown(statusCounts);
        int CountOf(params IssueStatus[] statuses) => breakdown.Where(item => statuses.Contains(item.Status)).Sum(item => item.Count);

        var pendingConfirmation = await myIssues.CountAsync(
            issue => issue.Status == IssueStatus.Resolved && issue.ResolutionConfirmedAt == null,
            cancellationToken);

        var recentReports = await myIssues
            .OrderByDescending(issue => issue.CreatedAt)
            .Take(5)
            .Select(MappingExtensions.IssueSummaryProjection)
            .ToListAsync(cancellationToken);

        var recentNotifications = await db.Notifications
            .AsNoTracking()
            .Where(notification => notification.UserId == viewer.UserId)
            .OrderByDescending(notification => notification.CreatedAt)
            .Take(5)
            .Select(MappingExtensions.NotificationProjection)
            .ToListAsync(cancellationToken);

        _ = now;
        return new CitizenDashboardDto(
            TotalReports: breakdown.Sum(item => item.Count),
            OpenReports: CountOf(DashboardAggregations.OpenStatuses),
            ResolvedReports: CountOf(IssueStatus.Resolved),
            RejectedReports: CountOf(IssueStatus.Rejected),
            PendingConfirmation: pendingConfirmation,
            StatusBreakdown: breakdown,
            RecentReports: recentReports,
            RecentNotifications: recentNotifications);
    }
}

public sealed record GetStaffDashboardQuery : IQuery<StaffDashboardDto>;

public sealed class GetStaffDashboardQueryHandler(
    IAppDbContext db,
    IssueViewerProvider viewerProvider) : IRequestHandler<GetStaffDashboardQuery, StaffDashboardDto>
{
    public async Task<StaffDashboardDto> Handle(GetStaffDashboardQuery request, CancellationToken cancellationToken)
    {
        var viewer = await viewerProvider.GetAsync(cancellationToken);
        var myIssues = db.Issues.AsNoTracking().Where(issue => issue.AssignedToId == viewer.UserId);

        var statusCounts = await myIssues
            .GroupBy(issue => issue.Status)
            .Select(group => new DashboardAggregations.StatusCount(group.Key, group.Count()))
            .ToListAsync(cancellationToken);
        var breakdown = DashboardAggregations.ToStatusBreakdown(statusCounts);

        int CountOf(params IssueStatus[] statuses) => breakdown.Where(item => statuses.Contains(item.Status)).Sum(item => item.Count);

        // "Resolved by me" is derived from the status history so it remains correct after reassignment.
        var resolutionDurations = await db.StatusHistory
            .AsNoTracking()
            .Where(history => history.ChangedById == viewer.UserId && history.ToStatus == IssueStatus.Resolved)
            .Select(history => new DashboardAggregations.IssueDates(history.Issue!.CreatedAt, history.ChangedAt))
            .ToListAsync(cancellationToken);

        var totalAssignments = await db.Assignments
            .AsNoTracking()
            .CountAsync(assignment => assignment.AssignedToId == viewer.UserId, cancellationToken);

        var recentAssigned = await myIssues
            .OrderByDescending(issue => issue.UpdatedAt)
            .Take(5)
            .Select(MappingExtensions.IssueSummaryProjection)
            .ToListAsync(cancellationToken);

        return new StaffDashboardDto(
            ActiveAssignments: CountOf(IssueStatus.Assigned, IssueStatus.InProgress, IssueStatus.Reopened),
            InProgress: CountOf(IssueStatus.InProgress),
            ResolvedByMe: resolutionDurations.Count,
            TotalAssignments: totalAssignments,
            AverageResolutionHours: DashboardAggregations.AverageResolutionHours(resolutionDurations),
            StatusBreakdown: breakdown,
            RecentAssigned: recentAssigned);
    }
}

public sealed record GetManagerDashboardQuery : IQuery<ManagerDashboardDto>;

public sealed class GetManagerDashboardQueryHandler(
    IAppDbContext db,
    IssueViewerProvider viewerProvider,
    UserManager<ApplicationUser> userManager,
    TimeProvider clock) : IRequestHandler<GetManagerDashboardQuery, ManagerDashboardDto>
{
    public async Task<ManagerDashboardDto> Handle(GetManagerDashboardQuery request, CancellationToken cancellationToken)
    {
        var viewer = await viewerProvider.GetAsync(cancellationToken);
        if (viewer.Role is not (AppRoles.DepartmentManager or AppRoles.Admin))
        {
            throw new ForbiddenException("Only department managers and administrators can access the department dashboard.");
        }

        if (viewer.DepartmentId is not { } departmentId)
        {
            throw new BadRequestException("Your account is not assigned to a department.");
        }

        var department = await db.Departments.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == departmentId, cancellationToken)
                         ?? throw new NotFoundException("Department", departmentId);

        var now = clock.GetUtcNow().UtcDateTime;
        var departmentIssues = db.Issues.AsNoTracking().Where(issue => issue.DepartmentId == departmentId);

        var statusCounts = await departmentIssues
            .GroupBy(issue => issue.Status)
            .Select(group => new DashboardAggregations.StatusCount(group.Key, group.Count()))
            .ToListAsync(cancellationToken);
        var breakdown = DashboardAggregations.ToStatusBreakdown(statusCounts);
        int CountOf(params IssueStatus[] statuses) => breakdown.Where(item => statuses.Contains(item.Status)).Sum(item => item.Count);

        var triageStatuses = new[] { IssueStatus.Submitted, IssueStatus.UnderReview, IssueStatus.Approved, IssueStatus.Reopened };
        var unassignedTriageCount = await db.Issues.CountAsync(
            issue => issue.DepartmentId == null && triageStatuses.Contains(issue.Status),
            cancellationToken);

        var dateRows = await departmentIssues
            .Select(issue => new DashboardAggregations.IssueDates(issue.CreatedAt, issue.ResolvedAt))
            .ToListAsync(cancellationToken);

        var monthlyTrend = DashboardAggregations.BuildMonthlyTrend(dateRows, now);

        var categoryCounts = await departmentIssues
            .GroupBy(issue => new { issue.CategoryId, issue.Category!.Name })
            .Select(group => new CategoryCountDto(group.Key.CategoryId, group.Key.Name, group.Count()))
            .ToListAsync(cancellationToken);
        var issuesByCategory = categoryCounts.OrderByDescending(item => item.Count).ThenBy(item => item.CategoryName).ToList();

        var departmentStaff = (await userManager.GetUsersInRoleAsync(AppRoles.Staff))
            .Where(user => user.DepartmentId == departmentId)
            .ToList();
        var staffIds = departmentStaff.Select(user => user.Id).ToList();

        var activeWorkStatuses = new[] { IssueStatus.Assigned, IssueStatus.InProgress, IssueStatus.Reopened };
        var activeWorkload = await departmentIssues
            .Where(issue => issue.AssignedToId != null && staffIds.Contains(issue.AssignedToId.Value) && activeWorkStatuses.Contains(issue.Status))
            .GroupBy(issue => issue.AssignedToId!.Value)
            .Select(group => new { StaffId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.StaffId, item => item.Count, cancellationToken);

        var resolvedWorkload = await departmentIssues
            .Where(issue => issue.AssignedToId != null && staffIds.Contains(issue.AssignedToId.Value) && issue.Status == IssueStatus.Resolved)
            .GroupBy(issue => issue.AssignedToId!.Value)
            .Select(group => new { StaffId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.StaffId, item => item.Count, cancellationToken);

        var staffWorkload = departmentStaff
            .OrderBy(user => user.FirstName)
            .ThenBy(user => user.LastName)
            .Select(user => new StaffWorkloadDto(
                user.Id,
                user.FullName,
                user.Email ?? string.Empty,
                activeWorkload.GetValueOrDefault(user.Id),
                resolvedWorkload.GetValueOrDefault(user.Id)))
            .ToList();

        var recentIssues = await departmentIssues
            .OrderByDescending(issue => issue.UpdatedAt)
            .Take(5)
            .Select(MappingExtensions.IssueSummaryProjection)
            .ToListAsync(cancellationToken);

        var resolvedStatuses = new[] { IssueStatus.Resolved, IssueStatus.Rejected };
        return new ManagerDashboardDto(
            DepartmentId: department.Id,
            DepartmentName: department.Name,
            AssignedIssues: breakdown.Sum(item => item.Count),
            CompletedIssues: CountOf(IssueStatus.Resolved),
            OutstandingIssues: breakdown.Where(item => !resolvedStatuses.Contains(item.Status)).Sum(item => item.Count),
            UnassignedTriageCount: unassignedTriageCount,
            ReopenedCount: CountOf(IssueStatus.Reopened),
            AverageResolutionHours: DashboardAggregations.AverageResolutionHours(dateRows),
            StaffWorkload: staffWorkload,
            IssuesByCategory: issuesByCategory,
            MonthlyTrend: monthlyTrend,
            RecentIssues: recentIssues);
    }
}

public sealed record GetAdminDashboardQuery : IQuery<AdminDashboardDto>;

public sealed class GetAdminDashboardQueryHandler(
    IAppDbContext db,
    TimeProvider clock) : IRequestHandler<GetAdminDashboardQuery, AdminDashboardDto>
{
    public async Task<AdminDashboardDto> Handle(GetAdminDashboardQuery request, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var issues = db.Issues.AsNoTracking();

        var statusCounts = await issues
            .GroupBy(issue => issue.Status)
            .Select(group => new DashboardAggregations.StatusCount(group.Key, group.Count()))
            .ToListAsync(cancellationToken);
        var breakdown = DashboardAggregations.ToStatusBreakdown(statusCounts);
        int CountOf(params IssueStatus[] statuses) => breakdown.Where(item => statuses.Contains(item.Status)).Sum(item => item.Count);

        var totalIssues = breakdown.Sum(item => item.Count);
        var resolvedIssues = CountOf(IssueStatus.Resolved);
        var rejectedIssues = CountOf(IssueStatus.Rejected);
        var decidable = totalIssues - rejectedIssues;
        var resolutionRate = decidable == 0 ? 0d : Math.Round(resolvedIssues / (double)decidable, 3);

        var dateRows = await issues
            .Select(issue => new DashboardAggregations.IssueDates(issue.CreatedAt, issue.ResolvedAt))
            .ToListAsync(cancellationToken);

        var categoryCounts = await issues
            .GroupBy(issue => new { issue.CategoryId, issue.Category!.Name })
            .Select(group => new CategoryCountDto(group.Key.CategoryId, group.Key.Name, group.Count()))
            .ToListAsync(cancellationToken);
        var issuesByCategory = categoryCounts.OrderByDescending(item => item.Count).ThenBy(item => item.CategoryName).ToList();

        var departmentPairs = await issues
            .Select(issue => new { issue.DepartmentId, DepartmentName = issue.Department != null ? issue.Department.Name : null })
            .ToListAsync(cancellationToken);
        var issuesByDepartment = departmentPairs
            .GroupBy(item => (item.DepartmentId, item.DepartmentName))
            .Select(group => new DepartmentCountDto(group.Key.DepartmentId, group.Key.DepartmentName ?? "Unassigned", group.Count()))
            .OrderByDescending(item => item.Count)
            .ToList();

        var coordinates = await issues
            .Where(issue => issue.Status != IssueStatus.Rejected)
            .Select(issue => new { issue.Latitude, issue.Longitude })
            .ToListAsync(cancellationToken);
        var topAreas = coordinates
            .GroupBy(coordinate => (Latitude: Math.Round(coordinate.Latitude, 2), Longitude: Math.Round(coordinate.Longitude, 2)))
            .Select(group => new GeoCellDto(group.Key.Latitude, group.Key.Longitude, group.Count()))
            .OrderByDescending(cell => cell.Count)
            .Take(8)
            .ToList();

        var recentIssues = await issues
            .OrderByDescending(issue => issue.CreatedAt)
            .Take(5)
            .Select(MappingExtensions.IssueSummaryProjection)
            .ToListAsync(cancellationToken);

        var totalUsers = await db.Users.CountAsync(cancellationToken);
        var totalDepartments = await db.Departments.CountAsync(cancellationToken);
        var totalCategories = await db.Categories.CountAsync(cancellationToken);

        return new AdminDashboardDto(
            TotalIssues: totalIssues,
            PendingIssues: CountOf(DashboardAggregations.OpenStatuses),
            ResolvedIssues: resolvedIssues,
            RejectedIssues: rejectedIssues,
            ResolutionRate: resolutionRate,
            AverageResolutionHours: DashboardAggregations.AverageResolutionHours(dateRows),
            TotalUsers: totalUsers,
            TotalDepartments: totalDepartments,
            TotalCategories: totalCategories,
            StatusBreakdown: breakdown,
            IssuesByCategory: issuesByCategory,
            IssuesByDepartment: issuesByDepartment,
            MonthlyTrend: DashboardAggregations.BuildMonthlyTrend(dateRows, now),
            TopAreas: topAreas,
            RecentIssues: recentIssues);
    }
}
