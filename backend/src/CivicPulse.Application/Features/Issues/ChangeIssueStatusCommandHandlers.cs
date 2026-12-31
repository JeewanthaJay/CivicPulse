using CivicPulse.Application.Common.Exceptions;
using CivicPulse.Application.Common.Interfaces;
using CivicPulse.Application.Common.Mapping;
using CivicPulse.Application.Common.Messaging;
using CivicPulse.Application.Common.Security;
using CivicPulse.Application.Common.Services;
using CivicPulse.Application.Dtos;
using CivicPulse.Domain.Enums;
using CivicPulse.Domain.Exceptions;
using CivicPulse.Domain.Workflows;
using Microsoft.EntityFrameworkCore;

namespace CivicPulse.Application.Features.Issues;

public sealed record ChangeIssueStatusCommand(Guid IssueId, IssueStatus NewStatus, string? Remarks = null) : ICommand<IssueDetailDto>;

public sealed class ChangeIssueStatusCommandHandler(
    IAppDbContext db,
    ICurrentUser currentUser,
    IssueViewerProvider viewerProvider,
    NotificationService notifications,
    AuditService audit,
    ISettingsService settings,
    TimeProvider clock) : IRequestHandler<ChangeIssueStatusCommand, IssueDetailDto>
{
    public async Task<IssueDetailDto> Handle(ChangeIssueStatusCommand request, CancellationToken cancellationToken)
    {
        var viewer = await viewerProvider.GetAsync(cancellationToken);
        var issue = await db.Issues
            .WithDetails()
            .FirstOrDefaultAsync(candidate => candidate.Id == request.IssueId, cancellationToken)
            ?? throw new NotFoundException("Issue", request.IssueId);

        if (!IssueAccessPolicy.CanView(issue, viewer))
        {
            throw new ForbiddenException("You do not have permission to view this issue.");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var policy = await settings.GetIssuePolicySettingsAsync(cancellationToken);

        if (!IssueWorkflow.CanTransition(issue.Status, request.NewStatus))
        {
            throw new InvalidStatusTransitionException(issue.Status, request.NewStatus);
        }

        if (request.NewStatus == IssueStatus.Assigned)
        {
            throw new BadRequestException("Use the assignment workflow to move an issue to Assigned.");
        }

        if (!IssueAccessPolicy.CanChangeStatus(issue, request.NewStatus, viewer, now, policy.ReopenWindowDays))
        {
            throw new ForbiddenException("You are not allowed to perform this status change.");
        }

        var previousStatus = issue.Status;
        issue.ChangeStatus(request.NewStatus, viewer.UserId, request.Remarks, now);

        audit.Log(
            "issue.status_changed",
            "Issue",
            issue.Id,
            $"Issue {issue.ReferenceNumber}: {previousStatus} -> {request.NewStatus}.");

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException("This issue was modified by someone else. Refresh the page and try again.");
        }

        await QueueStatusNotificationsAsync(issue, previousStatus, viewer.UserId, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await notifications.DispatchAsync(cancellationToken);

        return issue.ToDetailDto(viewer, now, policy.ReopenWindowDays);
    }

    private async Task QueueStatusNotificationsAsync(
        Domain.Entities.Issue issue,
        IssueStatus previousStatus,
        Guid actorId,
        CancellationToken cancellationToken)
    {
        _ = previousStatus;
        var label = StatusLabels.For(issue.Status);
        var type = issue.Status switch
        {
            IssueStatus.Resolved => NotificationType.IssueResolved,
            IssueStatus.Reopened => NotificationType.IssueReopened,
            _ => NotificationType.IssueStatusChanged
        };

        var latestRemarks = issue.StatusHistory
            .OrderByDescending(entry => entry.ChangedAt)
            .FirstOrDefault()?.Remarks;

        var message = string.IsNullOrWhiteSpace(latestRemarks)
            ? $"Issue {issue.ReferenceNumber} is now \"{label}\"."
            : $"Issue {issue.ReferenceNumber} is now \"{label}\". Remarks: {NotificationText.Truncate(latestRemarks, 200)}";

        var recipients = new HashSet<Guid>();
        if (issue.ReporterId != actorId)
        {
            recipients.Add(issue.ReporterId);
        }

        if (issue.AssignedToId is { } assigneeId && assigneeId != actorId)
        {
            recipients.Add(assigneeId);
        }

        foreach (var recipient in recipients)
        {
            notifications.Add(recipient, type, $"Issue {issue.ReferenceNumber}: {label}", message, issue.Id);
        }

        await Task.CompletedTask;
        cancellationToken.ThrowIfCancellationRequested();
    }
}

public sealed record ConfirmIssueResolutionCommand(Guid IssueId) : ICommand<IssueDetailDto>;

/// <summary>Lets the reporting citizen confirm that a resolved issue was actually fixed.</summary>
public sealed class ConfirmIssueResolutionCommandHandler(
    IAppDbContext db,
    IssueViewerProvider viewerProvider,
    NotificationService notifications,
    AuditService audit,
    ISettingsService settings,
    TimeProvider clock) : IRequestHandler<ConfirmIssueResolutionCommand, IssueDetailDto>
{
    public async Task<IssueDetailDto> Handle(ConfirmIssueResolutionCommand request, CancellationToken cancellationToken)
    {
        var viewer = await viewerProvider.GetAsync(cancellationToken);
        var issue = await db.Issues
            .WithDetails()
            .FirstOrDefaultAsync(candidate => candidate.Id == request.IssueId, cancellationToken)
            ?? throw new NotFoundException("Issue", request.IssueId);

        if (!IssueAccessPolicy.CanView(issue, viewer))
        {
            throw new ForbiddenException("You do not have permission to view this issue.");
        }

        // Only the reporting citizen may confirm; anyone else is an authorization failure (403) rather than a domain error.
        if (viewer.Role != Domain.Security.AppRoles.Citizen || issue.ReporterId != viewer.UserId)
        {
            throw new ForbiddenException("Only the citizen who reported the issue can confirm its resolution.");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        issue.ConfirmResolution(viewer.UserId, now);

        audit.Log("issue.resolution_confirmed", "Issue", issue.Id, $"The reporter confirmed the resolution of {issue.ReferenceNumber}.");

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException("This issue was modified by someone else. Refresh the page and try again.");
        }

        if (issue.AssignedToId is { } assigneeId && assigneeId != viewer.UserId)
        {
            notifications.Add(
                assigneeId,
                NotificationType.IssueStatusChanged,
                $"Resolution confirmed for {issue.ReferenceNumber}",
                "The citizen confirmed that the issue has been resolved.",
                issue.Id);
            await db.SaveChangesAsync(cancellationToken);
            await notifications.DispatchAsync(cancellationToken);
        }

        var policy = await settings.GetIssuePolicySettingsAsync(cancellationToken);
        return issue.ToDetailDto(viewer, now, policy.ReopenWindowDays);
    }
}

public static class StatusLabels
{
    public static string For(IssueStatus status) => status switch
    {
        IssueStatus.Submitted => "Submitted",
        IssueStatus.UnderReview => "Under review",
        IssueStatus.Approved => "Approved",
        IssueStatus.Assigned => "Assigned",
        IssueStatus.InProgress => "In progress",
        IssueStatus.Resolved => "Resolved",
        IssueStatus.Rejected => "Rejected",
        IssueStatus.Reopened => "Reopened",
        _ => status.ToString()
    };
}

public static class NotificationText
{
    public static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..(maxLength - 1)].TrimEnd() + "…";
}
