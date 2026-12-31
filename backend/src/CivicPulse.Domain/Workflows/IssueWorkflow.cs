using CivicPulse.Domain.Enums;
using CivicPulse.Domain.Security;

namespace CivicPulse.Domain.Workflows;

/// <summary>
/// Single source of truth for allowed issue status transitions and which roles may perform them.
/// </summary>
public static class IssueWorkflow
{
    private static readonly IReadOnlyDictionary<IssueStatus, IssueStatus[]> AllowedTransitions =
        new Dictionary<IssueStatus, IssueStatus[]>
        {
            [IssueStatus.Submitted] = [IssueStatus.UnderReview, IssueStatus.Rejected],
            [IssueStatus.UnderReview] = [IssueStatus.Approved, IssueStatus.Rejected],
            [IssueStatus.Approved] = [IssueStatus.Assigned],
            [IssueStatus.Assigned] = [IssueStatus.InProgress],
            [IssueStatus.InProgress] = [IssueStatus.Resolved],
            [IssueStatus.Resolved] = [IssueStatus.Reopened],
            [IssueStatus.Rejected] = [],
            [IssueStatus.Reopened] = [IssueStatus.UnderReview, IssueStatus.Assigned]
        };

    /// <summary>Statuses considered still open/in-flight for dashboards and duplicate checks.</summary>
    public static bool IsActiveStatus(IssueStatus status) => status is
        IssueStatus.Submitted or
        IssueStatus.UnderReview or
        IssueStatus.Approved or
        IssueStatus.Assigned or
        IssueStatus.InProgress or
        IssueStatus.Reopened;

    public static IReadOnlyList<IssueStatus> AllowedNextStatuses(IssueStatus current) =>
        AllowedTransitions.TryGetValue(current, out var next) ? next : [];

    public static bool CanTransition(IssueStatus from, IssueStatus to) =>
        AllowedTransitions.TryGetValue(from, out var next) && next.Contains(to);

    /// <summary>
    /// Role-based check layered on top of the transition table. Resource ownership checks
    /// (is this the reporter / assignee / manager of the issue's department) are resolved by the caller.
    /// </summary>
    public static bool IsTransitionPermittedForRole(
        IssueStatus from,
        IssueStatus to,
        string role,
        bool isReporter,
        bool isAssignedStaff,
        bool isWithinReopenWindow = true)
    {
        if (!CanTransition(from, to))
        {
            return false;
        }

        // Moving an issue into "Assigned" requires an assignee and must go through the assignment workflow.
        if (to == IssueStatus.Assigned)
        {
            return role is AppRoles.Admin or AppRoles.DepartmentManager;
        }

        return role switch
        {
            AppRoles.Admin => true,
            AppRoles.DepartmentManager => true,
            AppRoles.Staff => isAssignedStaff && from switch
            {
                IssueStatus.Assigned when to == IssueStatus.InProgress => true,
                IssueStatus.InProgress when to == IssueStatus.Resolved => true,
                _ => false
            },
            AppRoles.Citizen => isReporter
                               && from == IssueStatus.Resolved
                               && to == IssueStatus.Reopened
                               && isWithinReopenWindow,
            _ => false
        };
    }
}
