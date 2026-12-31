using CivicPulse.Application.Common.Interfaces;
using CivicPulse.Application.Dtos;
using CivicPulse.Domain.Entities;
using CivicPulse.Domain.Enums;
using CivicPulse.Domain.Security;
using CivicPulse.Domain.Workflows;

namespace CivicPulse.Application.Common.Security;

/// <summary>Identity of the caller used for resource-based authorization decisions.</summary>
public sealed record IssueViewer(Guid UserId, string Role, Guid? DepartmentId)
{
    public static IssueViewer From(ICurrentUser currentUser) => new(
        currentUser.RequireUserId(),
        currentUser.Role ?? AppRoles.Citizen,
        null);
}

/// <summary>
/// Resource-based authorization rules for an issue. Every handler that reads or mutates an issue funnels
/// through these methods so that permissions stay consistent across the API and SignalR surface.
/// </summary>
public static class IssueAccessPolicy
{
    public static bool CanView(Issue issue, IssueViewer viewer)
    {
        return viewer.Role switch
        {
            AppRoles.Admin => true,
            AppRoles.DepartmentManager => issue.DepartmentId is null || (viewer.DepartmentId is not null && issue.DepartmentId == viewer.DepartmentId),
            AppRoles.Staff => issue.AssignedToId == viewer.UserId,
            AppRoles.Citizen => issue.ReporterId == viewer.UserId,
            _ => false
        };
    }

    public static bool CanEditDetails(Issue issue, IssueViewer viewer) =>
        viewer.Role == AppRoles.Citizen && issue.ReporterId == viewer.UserId && issue.Status == IssueStatus.Submitted;

    public static bool CanUploadImages(Issue issue, IssueViewer viewer)
    {
        return viewer.Role switch
        {
            AppRoles.Citizen => issue.ReporterId == viewer.UserId && issue.Status is IssueStatus.Submitted or IssueStatus.UnderReview or IssueStatus.Reopened,
            AppRoles.Staff => issue.AssignedToId == viewer.UserId && issue.Status != IssueStatus.Rejected,
            AppRoles.DepartmentManager => CanView(issue, viewer) && issue.Status != IssueStatus.Rejected,
            AppRoles.Admin => true,
            _ => false
        };
    }

    public static bool CanComment(Issue issue, IssueViewer viewer) => viewer.Role switch
    {
        AppRoles.Admin => true,
        AppRoles.DepartmentManager => CanView(issue, viewer),
        AppRoles.Staff => issue.AssignedToId == viewer.UserId,
        AppRoles.Citizen => issue.ReporterId == viewer.UserId,
        _ => false
    };

    public static bool CanViewInternalNotes(Issue issue, IssueViewer viewer) =>
        viewer.Role is AppRoles.Staff or AppRoles.DepartmentManager or AppRoles.Admin && CanView(issue, viewer);

    public static bool CanAssign(Issue issue, IssueViewer viewer)
    {
        if (issue.Status is not (IssueStatus.Approved or IssueStatus.Reopened or IssueStatus.Assigned or IssueStatus.InProgress))
        {
            return false;
        }

        return viewer.Role switch
        {
            AppRoles.Admin => true,
            AppRoles.DepartmentManager => viewer.DepartmentId is not null
                                         && (issue.DepartmentId is null || issue.DepartmentId == viewer.DepartmentId),
            _ => false
        };
    }

    public static bool CanConfirmResolution(Issue issue, IssueViewer viewer) =>
        viewer.Role == AppRoles.Citizen
        && issue.ReporterId == viewer.UserId
        && issue.Status == IssueStatus.Resolved
        && issue.ResolutionConfirmedAt is null;

    public static bool CanViewDuplicates(Issue issue, IssueViewer viewer) =>
        issue.ReporterId == viewer.UserId || (viewer.Role is AppRoles.Staff or AppRoles.DepartmentManager or AppRoles.Admin && CanView(issue, viewer));

    public static bool IsWithinReopenWindow(Issue issue, DateTime nowUtc, int reopenWindowDays)
    {
        if (issue.Status != IssueStatus.Resolved || issue.ResolvedAt is null)
        {
            return false;
        }

        return nowUtc <= issue.ResolvedAt.Value.AddDays(reopenWindowDays);
    }

    public static bool CanChangeStatus(
        Issue issue,
        IssueStatus newStatus,
        IssueViewer viewer,
        DateTime nowUtc,
        int reopenWindowDays)
    {
        if (!IssueWorkflow.CanTransition(issue.Status, newStatus))
        {
            return false;
        }

        var withinWindow = IsWithinReopenWindow(issue, nowUtc, reopenWindowDays);
        var isReporter = issue.ReporterId == viewer.UserId;
        var isAssignedStaff = issue.AssignedToId == viewer.UserId;

        if (!IssueWorkflow.IsTransitionPermittedForRole(issue.Status, newStatus, viewer.Role, isReporter, isAssignedStaff, withinWindow))
        {
            return false;
        }

        return viewer.Role switch
        {
            AppRoles.Admin => true,
            AppRoles.DepartmentManager => CanView(issue, viewer),
            AppRoles.Staff => issue.AssignedToId == viewer.UserId,
            AppRoles.Citizen => issue.ReporterId == viewer.UserId && withinWindow,
            _ => false
        };
    }

    public static IReadOnlyList<IssueStatus> AllowedTransitions(Issue issue, IssueViewer viewer, DateTime nowUtc, int reopenWindowDays) =>
        IssueWorkflow.AllowedNextStatuses(issue.Status)
            .Where(next => CanChangeStatus(issue, next, viewer, nowUtc, reopenWindowDays))
            .ToList();

    public static IssuePermissionDto ToPermissions(Issue issue, IssueViewer viewer, DateTime nowUtc, int reopenWindowDays) => new(
        CanEdit: CanEditDetails(issue, viewer),
        CanChangeStatus: AllowedTransitions(issue, viewer, nowUtc, reopenWindowDays).Count > 0,
        CanAssign: CanAssign(issue, viewer),
        CanComment: CanComment(issue, viewer),
        CanUploadImages: CanUploadImages(issue, viewer),
        CanConfirmResolution: CanConfirmResolution(issue, viewer),
        CanReopen: CanChangeStatus(issue, IssueStatus.Reopened, viewer, nowUtc, reopenWindowDays),
        CanViewInternalNotes: CanViewInternalNotes(issue, viewer),
        CanViewDuplicates: CanViewDuplicates(issue, viewer),
        IsReporter: issue.ReporterId == viewer.UserId,
        IsAssignedStaff: issue.AssignedToId == viewer.UserId);
}
