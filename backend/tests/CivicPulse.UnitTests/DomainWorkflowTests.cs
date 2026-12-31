using CivicPulse.Domain.Enums;
using CivicPulse.Domain.Security;
using CivicPulse.Domain.Workflows;

namespace CivicPulse.UnitTests;

public sealed class DomainWorkflowTests
{
    [Fact]
    public void Transition_table_matches_the_documented_lifecycle()
    {
        var expected = new Dictionary<IssueStatus, IssueStatus[]>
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

        foreach (var status in Enum.GetValues<IssueStatus>())
        {
            Assert.True(expected.ContainsKey(status), $"No expected transitions were declared for {status}.");
            Assert.Equal(expected[status], IssueWorkflow.AllowedNextStatuses(status));
        }

        // Every status is covered and every declared target is itself a valid status.
        Assert.Equal(Enum.GetValues<IssueStatus>().Length, expected.Count);
        Assert.All(expected.Values.SelectMany(next => next), target => Assert.True(Enum.IsDefined(target)));
        // No self-transitions and Rejected is terminal.
        Assert.All(Enum.GetValues<IssueStatus>(), status => Assert.False(IssueWorkflow.CanTransition(status, status)));
        Assert.Empty(IssueWorkflow.AllowedNextStatuses(IssueStatus.Rejected));
    }

    [Fact]
    public void CanTransition_is_true_exactly_for_the_declared_pairs()
    {
        var allowed = new HashSet<(IssueStatus From, IssueStatus To)>
        {
            (IssueStatus.Submitted, IssueStatus.UnderReview),
            (IssueStatus.Submitted, IssueStatus.Rejected),
            (IssueStatus.UnderReview, IssueStatus.Approved),
            (IssueStatus.UnderReview, IssueStatus.Rejected),
            (IssueStatus.Approved, IssueStatus.Assigned),
            (IssueStatus.Assigned, IssueStatus.InProgress),
            (IssueStatus.InProgress, IssueStatus.Resolved),
            (IssueStatus.Resolved, IssueStatus.Reopened),
            (IssueStatus.Reopened, IssueStatus.UnderReview),
            (IssueStatus.Reopened, IssueStatus.Assigned)
        };

        foreach (var from in Enum.GetValues<IssueStatus>())
        {
            foreach (var to in Enum.GetValues<IssueStatus>())
            {
                Assert.Equal(allowed.Contains((from, to)), IssueWorkflow.CanTransition(from, to));
            }
        }

        // Undefined enum values never transition anywhere.
        Assert.False(IssueWorkflow.CanTransition((IssueStatus)0, IssueStatus.UnderReview));
        Assert.False(IssueWorkflow.CanTransition(IssueStatus.Submitted, (IssueStatus)999));
        Assert.Empty(IssueWorkflow.AllowedNextStatuses((IssueStatus)999));
    }

    [Theory]
    [InlineData(IssueStatus.Submitted, true)]
    [InlineData(IssueStatus.UnderReview, true)]
    [InlineData(IssueStatus.Approved, true)]
    [InlineData(IssueStatus.Assigned, true)]
    [InlineData(IssueStatus.InProgress, true)]
    [InlineData(IssueStatus.Reopened, true)]
    [InlineData(IssueStatus.Resolved, false)]
    [InlineData(IssueStatus.Rejected, false)]
    public void Active_status_classification_matches_the_workflow(IssueStatus status, bool expected)
    {
        Assert.Equal(expected, IssueWorkflow.IsActiveStatus(status));
    }

    [Fact]
    public void Only_managers_and_admins_can_move_an_issue_into_assigned_via_a_status_change()
    {
        // Approved -> Assigned and Reopened -> Assigned are the two transitions that target Assigned.
        foreach (var from in new[] { IssueStatus.Approved, IssueStatus.Reopened })
        {
            Assert.True(IssueWorkflow.CanTransition(from, IssueStatus.Assigned));

            foreach (var role in AppRoles.All)
            {
                var expected = role is AppRoles.Admin or AppRoles.DepartmentManager;
                Assert.Equal(expected, IssueWorkflow.IsTransitionPermittedForRole(from, IssueStatus.Assigned, role, isReporter: true, isAssignedStaff: true));
                Assert.Equal(expected, IssueWorkflow.IsTransitionPermittedForRole(from, IssueStatus.Assigned, role, isReporter: false, isAssignedStaff: false));
            }

            Assert.False(IssueWorkflow.IsTransitionPermittedForRole(from, IssueStatus.Assigned, "Mayor", isReporter: false, isAssignedStaff: false));
        }
    }

    [Fact]
    public void Managers_and_admins_may_perform_every_declared_transition()
    {
        foreach (var from in Enum.GetValues<IssueStatus>())
        {
            foreach (var to in IssueWorkflow.AllowedNextStatuses(from))
            {
                foreach (var role in new[] { AppRoles.Admin, AppRoles.DepartmentManager })
                {
                    Assert.True(
                        IssueWorkflow.IsTransitionPermittedForRole(from, to, role, isReporter: false, isAssignedStaff: false, isWithinReopenWindow: false),
                        $"{role} should be able to move {from} -> {to}.");
                }
            }
        }
    }

    [Fact]
    public void Staff_can_only_start_and_finish_work_on_issues_assigned_to_them()
    {
        // The two staff steps succeed only for the assignee.
        Assert.True(IssueWorkflow.IsTransitionPermittedForRole(IssueStatus.Assigned, IssueStatus.InProgress, AppRoles.Staff, isReporter: false, isAssignedStaff: true));
        Assert.True(IssueWorkflow.IsTransitionPermittedForRole(IssueStatus.InProgress, IssueStatus.Resolved, AppRoles.Staff, isReporter: false, isAssignedStaff: true));
        Assert.False(IssueWorkflow.IsTransitionPermittedForRole(IssueStatus.Assigned, IssueStatus.InProgress, AppRoles.Staff, isReporter: false, isAssignedStaff: false));
        Assert.False(IssueWorkflow.IsTransitionPermittedForRole(IssueStatus.InProgress, IssueStatus.Resolved, AppRoles.Staff, isReporter: true, isAssignedStaff: false));

        // Every other valid transition is denied to staff, even when they are the assignee (or reporter).
        var allowedPairs = Enum.GetValues<IssueStatus>()
            .SelectMany(from => IssueWorkflow.AllowedNextStatuses(from).Select(to => (From: from, To: to)))
            .ToList();
        foreach (var (from, to) in allowedPairs)
        {
            var isStaffStep = (from == IssueStatus.Assigned && to == IssueStatus.InProgress)
                              || (from == IssueStatus.InProgress && to == IssueStatus.Resolved);
            Assert.Equal(
                isStaffStep,
                IssueWorkflow.IsTransitionPermittedForRole(from, to, AppRoles.Staff, isReporter: true, isAssignedStaff: true));
        }
    }

    [Fact]
    public void Citizens_can_only_reopen_their_own_resolved_issue_inside_the_reopen_window()
    {
        Assert.True(IssueWorkflow.IsTransitionPermittedForRole(IssueStatus.Resolved, IssueStatus.Reopened, AppRoles.Citizen, isReporter: true, isAssignedStaff: false, isWithinReopenWindow: true));

        // Outside the window, for someone else's report, or for staff/other transitions it is denied.
        Assert.False(IssueWorkflow.IsTransitionPermittedForRole(IssueStatus.Resolved, IssueStatus.Reopened, AppRoles.Citizen, isReporter: true, isAssignedStaff: false, isWithinReopenWindow: false));
        Assert.False(IssueWorkflow.IsTransitionPermittedForRole(IssueStatus.Resolved, IssueStatus.Reopened, AppRoles.Citizen, isReporter: false, isAssignedStaff: false, isWithinReopenWindow: true));
        Assert.False(IssueWorkflow.IsTransitionPermittedForRole(IssueStatus.Resolved, IssueStatus.Reopened, AppRoles.Citizen, isReporter: false, isAssignedStaff: true, isWithinReopenWindow: true));
        // The default for the reopen window is "inside the window".
        Assert.True(IssueWorkflow.IsTransitionPermittedForRole(IssueStatus.Resolved, IssueStatus.Reopened, AppRoles.Citizen, isReporter: true, isAssignedStaff: false));

        foreach (var (from, to) in new[]
                 {
                     (IssueStatus.Submitted, IssueStatus.UnderReview),
                     (IssueStatus.Submitted, IssueStatus.Rejected),
                     (IssueStatus.UnderReview, IssueStatus.Approved),
                     (IssueStatus.UnderReview, IssueStatus.Rejected),
                     (IssueStatus.Approved, IssueStatus.Assigned),
                     (IssueStatus.Assigned, IssueStatus.InProgress),
                     (IssueStatus.InProgress, IssueStatus.Resolved),
                     (IssueStatus.Reopened, IssueStatus.UnderReview),
                     (IssueStatus.Reopened, IssueStatus.Assigned)
                 })
        {
            Assert.False(IssueWorkflow.IsTransitionPermittedForRole(from, to, AppRoles.Citizen, isReporter: true, isAssignedStaff: false));
        }
    }

    [Fact]
    public void Permissions_require_a_declared_transition_and_a_known_role()
    {
        // Even a manager cannot perform a transition that is not in the table.
        Assert.False(IssueWorkflow.IsTransitionPermittedForRole(IssueStatus.Submitted, IssueStatus.Resolved, AppRoles.Admin, isReporter: true, isAssignedStaff: true));
        Assert.False(IssueWorkflow.IsTransitionPermittedForRole(IssueStatus.Rejected, IssueStatus.UnderReview, AppRoles.DepartmentManager, isReporter: true, isAssignedStaff: true));
        Assert.False(IssueWorkflow.IsTransitionPermittedForRole(IssueStatus.InProgress, IssueStatus.Reopened, AppRoles.Admin, isReporter: true, isAssignedStaff: true));

        // Unknown, differently-cased and empty role names are denied for every valid transition.
        foreach (var role in new[] { string.Empty, "admin", "ADMIN", "Citizen ", "Moderator", "System" })
        {
            Assert.False(IssueWorkflow.IsTransitionPermittedForRole(IssueStatus.Submitted, IssueStatus.UnderReview, role, isReporter: true, isAssignedStaff: true));
            Assert.False(IssueWorkflow.IsTransitionPermittedForRole(IssueStatus.Approved, IssueStatus.Assigned, role, isReporter: true, isAssignedStaff: true));
        }
    }
}
