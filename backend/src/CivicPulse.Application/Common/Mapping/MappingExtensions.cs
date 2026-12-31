using System.Linq.Expressions;
using CivicPulse.Application.Common.Security;
using CivicPulse.Application.Dtos;
using CivicPulse.Domain.Constants;
using CivicPulse.Domain.Entities;
using CivicPulse.Domain.Enums;
using CivicPulse.Domain.Security;
using CivicPulse.Domain.Workflows;

namespace CivicPulse.Application.Common.Mapping;

public static class MappingExtensions
{
    /// <summary>Provider-translatable projection used by every issue list/dashboard query.</summary>
    public static readonly Expression<Func<Issue, IssueSummaryDto>> IssueSummaryProjection = issue => new IssueSummaryDto(
        issue.Id,
        issue.ReferenceNumber,
        issue.Title,
        issue.CategoryId,
        issue.Category!.Name,
        issue.Priority,
        issue.Status,
        issue.Address,
        issue.CreatedAt,
        issue.UpdatedAt,
        issue.ResolvedAt,
        issue.ResolutionConfirmedAt != null,
        (issue.Reporter!.FirstName + " " + issue.Reporter.LastName).Trim(),
        issue.AssignedTo != null ? (issue.AssignedTo.FirstName + " " + issue.AssignedTo.LastName).Trim() : null,
        issue.Department != null ? issue.Department.Name : null,
        issue.Images.Count,
        issue.Comments.Count(comment => !comment.IsInternal));

    private static readonly Func<Issue, IssueSummaryDto> CompiledSummary = IssueSummaryProjection.Compile();

    public static IssueSummaryDto ToSummaryDto(this Issue issue) => CompiledSummary(issue);

    public static IssueImageDto ToDto(this IssueImage image) => new(
        image.Id,
        $"/uploads/{image.StoredFileName}",
        image.OriginalFileName,
        image.ContentType,
        image.SizeBytes,
        image.CreatedAt);

    /// <summary>
    /// Builds the full issue DTO for a viewer. Requires Category, Reporter, Department, AssignedTo and Images
    /// navigation properties to be loaded (or projected) by the caller.
    /// </summary>
    public static IssueDetailDto ToDetailDto(this Issue issue, IssueViewer viewer, DateTime nowUtc, int reopenWindowDays)
    {
        var permissions = IssueAccessPolicy.ToPermissions(issue, viewer, nowUtc, reopenWindowDays);
        var transitions = IssueAccessPolicy.AllowedTransitions(issue, viewer, nowUtc, reopenWindowDays);

        return new IssueDetailDto(
            issue.Id,
            issue.ReferenceNumber,
            issue.Title,
            issue.Description,
            issue.CategoryId,
            issue.Category?.Name ?? string.Empty,
            issue.Priority,
            issue.Status,
            issue.Latitude,
            issue.Longitude,
            issue.Address,
            issue.ReporterId,
            FullName(issue.Reporter),
            issue.DepartmentId,
            issue.Department?.Name,
            issue.AssignedToId,
            issue.AssignedTo is null ? null : FullName(issue.AssignedTo),
            issue.CreatedAt,
            issue.UpdatedAt,
            issue.ResolvedAt,
            issue.ResolutionConfirmedAt,
            issue.RejectedAt,
            issue.Images.OrderBy(image => image.CreatedAt).Select(image => image.ToDto()).ToList(),
            permissions,
            transitions);
    }

    public static IssueHistoryDto ToDto(this IssueStatusHistory history) => new(
        history.Id,
        history.FromStatus,
        history.ToStatus,
        history.ChangedById,
        FullName(history.ChangedBy),
        history.ChangedAt,
        history.Remarks);

    public static IssueCommentDto ToDto(this IssueComment comment, string authorRole) => new(
        comment.Id,
        comment.AuthorId,
        FullName(comment.Author),
        authorRole,
        comment.Body,
        comment.IsInternal,
        comment.CreatedAt);

    /// <summary>Provider-translatable projection for assignment lists and single-assignment reloads.</summary>
    public static readonly Expression<Func<IssueAssignment, AssignmentDto>> AssignmentProjection = assignment => new AssignmentDto(
        assignment.Id,
        assignment.IssueId,
        assignment.Issue!.ReferenceNumber,
        assignment.Issue.Title,
        assignment.Issue.Status,
        assignment.DepartmentId,
        assignment.Department!.Name,
        assignment.AssignedToId,
        (assignment.AssignedTo!.FirstName + " " + assignment.AssignedTo.LastName).Trim(),
        assignment.AssignedById,
        (assignment.AssignedBy!.FirstName + " " + assignment.AssignedBy.LastName).Trim(),
        assignment.Remarks,
        assignment.AssignedAt,
        assignment.UpdatedAt,
        assignment.EndedAt,
        assignment.IsActive);

    private static readonly Func<IssueAssignment, AssignmentDto> CompiledAssignment = AssignmentProjection.Compile();

    public static AssignmentDto ToDto(this IssueAssignment assignment) => CompiledAssignment(assignment);

    public static readonly Expression<Func<Notification, NotificationDto>> NotificationProjection = notification => new NotificationDto(
        notification.Id,
        notification.Type,
        notification.Title,
        notification.Message,
        notification.IssueId,
        notification.IsRead,
        notification.CreatedAt,
        notification.ReadAt);

    private static readonly Func<Notification, NotificationDto> CompiledNotification = NotificationProjection.Compile();

    public static NotificationDto ToDto(this Notification notification) => CompiledNotification(notification);

    public static AuditLogDto ToDto(this AuditLog log) => new(
        log.Id,
        log.UserId,
        log.UserName,
        log.Action,
        log.EntityType,
        log.EntityId,
        log.Details,
        log.IpAddress,
        log.CreatedAt);

    public static DepartmentDto ToDto(this Department department, int staffCount = 0) => new(
        department.Id,
        department.Name,
        department.Code,
        department.Description,
        department.ContactEmail,
        department.ContactPhone,
        department.IsActive,
        staffCount);

    public static CategoryDto ToDto(this IssueCategory category) => new(
        category.Id,
        category.Name,
        category.Description,
        category.IsActive);

    public static AdminCategoryDto ToAdminDto(this IssueCategory category, int issueCount) => new(
        category.Id,
        category.Name,
        category.Description,
        category.IsActive,
        issueCount);

    public static UserProfileDto ToProfileDto(this ApplicationUser user, string role, string? departmentName) => new(
        user.Id,
        user.FirstName,
        user.LastName,
        user.FullName,
        user.Email ?? string.Empty,
        user.PhoneNumber,
        role,
        user.DepartmentId,
        departmentName,
        user.IsActive,
        user.CreatedAt);

    public static AdminUserDto ToAdminDto(this ApplicationUser user, string role, string? departmentName) => new(
        user.Id,
        user.FirstName,
        user.LastName,
        user.FullName,
        user.Email ?? string.Empty,
        user.PhoneNumber,
        role,
        user.DepartmentId,
        departmentName,
        user.IsActive,
        user.CreatedAt);

    public static SystemSettingDto ToDto(this SystemSetting setting) => new(
        setting.Key,
        setting.Value,
        setting.Description,
        SystemSettingKeys.Definitions.FirstOrDefault(definition => definition.Key == setting.Key)?.ValueType ?? "string",
        setting.UpdatedAt);

    /// <summary>Display name for a user reference; tolerates unloaded navigations.</summary>
    public static string FullName(ApplicationUser? user) =>
        user is null ? "Unknown user" : string.IsNullOrWhiteSpace(user.FullName) ? "Unknown user" : user.FullName;

    /// <summary>Resolves the caller's primary role from a list of role names (highest privilege wins).</summary>
    public static string PrimaryRole(IEnumerable<string> roles)
    {
        var set = roles as ICollection<string> ?? roles.ToList();
        if (set.Contains(AppRoles.Admin)) return AppRoles.Admin;
        if (set.Contains(AppRoles.DepartmentManager)) return AppRoles.DepartmentManager;
        if (set.Contains(AppRoles.Staff)) return AppRoles.Staff;
        return AppRoles.Citizen;
    }

    public static bool IsActiveStatus(IssueStatus status) => IssueWorkflow.IsActiveStatus(status);
}
