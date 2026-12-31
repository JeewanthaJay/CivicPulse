using CivicPulse.Domain.Enums;

namespace CivicPulse.Application.Dtos;

public sealed record StatusCountDto(IssueStatus Status, int Count);

public sealed record CategoryCountDto(Guid CategoryId, string CategoryName, int Count);

public sealed record DepartmentCountDto(Guid? DepartmentId, string DepartmentName, int Count);

public sealed record MonthlyTrendDto(int Year, int Month, int Reported, int Resolved);

public sealed record GeoCellDto(double Latitude, double Longitude, int Count);

public sealed record CitizenDashboardDto(
    int TotalReports,
    int OpenReports,
    int ResolvedReports,
    int RejectedReports,
    int PendingConfirmation,
    IReadOnlyList<StatusCountDto> StatusBreakdown,
    IReadOnlyList<IssueSummaryDto> RecentReports,
    IReadOnlyList<NotificationDto> RecentNotifications);

public sealed record StaffDashboardDto(
    int ActiveAssignments,
    int InProgress,
    int ResolvedByMe,
    int TotalAssignments,
    double? AverageResolutionHours,
    IReadOnlyList<StatusCountDto> StatusBreakdown,
    IReadOnlyList<IssueSummaryDto> RecentAssigned);

public sealed record StaffWorkloadDto(
    Guid StaffId,
    string FullName,
    string Email,
    int ActiveCount,
    int ResolvedCount);

public sealed record ManagerDashboardDto(
    Guid? DepartmentId,
    string? DepartmentName,
    int AssignedIssues,
    int CompletedIssues,
    int OutstandingIssues,
    int UnassignedTriageCount,
    int ReopenedCount,
    double? AverageResolutionHours,
    IReadOnlyList<StaffWorkloadDto> StaffWorkload,
    IReadOnlyList<CategoryCountDto> IssuesByCategory,
    IReadOnlyList<MonthlyTrendDto> MonthlyTrend,
    IReadOnlyList<IssueSummaryDto> RecentIssues);

public sealed record AdminDashboardDto(
    int TotalIssues,
    int PendingIssues,
    int ResolvedIssues,
    int RejectedIssues,
    double ResolutionRate,
    double? AverageResolutionHours,
    int TotalUsers,
    int TotalDepartments,
    int TotalCategories,
    IReadOnlyList<StatusCountDto> StatusBreakdown,
    IReadOnlyList<CategoryCountDto> IssuesByCategory,
    IReadOnlyList<DepartmentCountDto> IssuesByDepartment,
    IReadOnlyList<MonthlyTrendDto> MonthlyTrend,
    IReadOnlyList<GeoCellDto> TopAreas,
    IReadOnlyList<IssueSummaryDto> RecentIssues);
