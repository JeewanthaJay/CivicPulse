using CivicPulse.Application.Common.Exceptions;
using CivicPulse.Application.Common.Interfaces;
using CivicPulse.Application.Common.Mapping;
using CivicPulse.Application.Common.Messaging;
using CivicPulse.Application.Common.Security;
using CivicPulse.Application.Common.Services;
using CivicPulse.Application.Dtos;
using CivicPulse.Domain.Entities;
using CivicPulse.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace CivicPulse.Application.Features.Assignments;

public sealed class CreateAssignmentCommandHandler(
    IAppDbContext db,
    ICurrentUser currentUser,
    IssueViewerProvider viewerProvider,
    AssignmentTargetResolver targetResolver,
    NotificationService notifications,
    AuditService audit,
    TimeProvider clock) : IRequestHandler<CreateAssignmentRequest, AssignmentDto>
{
    public async Task<AssignmentDto> Handle(CreateAssignmentRequest request, CancellationToken cancellationToken)
    {
        var viewer = await viewerProvider.GetAsync(cancellationToken);
        var issue = await db.Issues
            .Include(candidate => candidate.Assignments)
            .FirstOrDefaultAsync(candidate => candidate.Id == request.IssueId, cancellationToken)
            ?? throw new NotFoundException("Issue", request.IssueId);

        if (!IssueAccessPolicy.CanView(issue, viewer))
        {
            throw new ForbiddenException("You do not have permission to access this issue.");
        }

        if (!IssueAccessPolicy.CanAssign(issue, viewer))
        {
            throw new ForbiddenException("You are not allowed to assign this issue in its current state.");
        }

        var (department, staff) = await targetResolver.ResolveAsync(viewer, request.DepartmentId, request.AssignedToId, cancellationToken);
        var now = clock.GetUtcNow().UtcDateTime;

        var previousAssigneeId = issue.AssignedToId;
        var previousStatus = issue.Status;

        foreach (var activeAssignment in issue.Assignments.Where(assignment => assignment.IsActive))
        {
            activeAssignment.Deactivate(now);
        }

        var assignment = IssueAssignment.Create(issue.Id, department.Id, staff.Id, viewer.UserId, request.Remarks, now);
        db.Assignments.Add(assignment);

        issue.Assign(department.Id, staff.Id, viewer.UserId, request.Remarks, now);
        audit.Log(
            previousAssigneeId is null ? "issue.assigned" : "issue.reassigned",
            "Issue",
            issue.Id,
            previousAssigneeId is null
                ? $"Issue {issue.ReferenceNumber} assigned to {staff.FullName} ({department.Name})."
                : $"Issue {issue.ReferenceNumber} reassigned to {staff.FullName} ({department.Name}).");

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException("This issue was modified by someone else. Refresh the page and try again.");
        }

        var actorName = currentUser.Name ?? "A manager";
        var statusChangedToAssigned = previousStatus is IssueStatus.Approved or IssueStatus.Reopened;

        if (previousAssigneeId != staff.Id)
        {
            notifications.Add(
                staff.Id,
                NotificationType.IssueAssigned,
                $"New issue assigned: {issue.ReferenceNumber}",
                $"{issue.Title} has been assigned to you by {actorName}.",
                issue.Id);

            if (issue.ReporterId != viewer.UserId && (previousAssigneeId is null || statusChangedToAssigned || issue.ReporterId != staff.Id))
            {
                notifications.Add(
                    issue.ReporterId,
                    NotificationType.IssueAssigned,
                    $"Issue {issue.ReferenceNumber} assigned",
                    $"Your report has been assigned to {staff.FullName} ({department.Name}).",
                    issue.Id);
            }

            if (previousAssigneeId is { } previousId && previousId != viewer.UserId && previousId != staff.Id)
            {
                notifications.Add(
                    previousId,
                    NotificationType.IssueStatusChanged,
                    $"Issue {issue.ReferenceNumber} reassigned",
                    $"Issue {issue.ReferenceNumber} has been reassigned to another staff member.",
                    issue.Id);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        await notifications.DispatchAsync(cancellationToken);

        var created = await db.Assignments
            .AsNoTracking()
            .Where(candidate => candidate.Id == assignment.Id)
            .Select(MappingExtensions.AssignmentProjection)
            .FirstAsync(cancellationToken);

        return created;
    }
}

public sealed record UpdateAssignmentCommand(Guid AssignmentId, Guid DepartmentId, Guid AssignedToId, string? Remarks = null) : ICommand<AssignmentDto>;

public sealed class UpdateAssignmentCommandHandler(
    IAppDbContext db,
    ICurrentUser currentUser,
    IssueViewerProvider viewerProvider,
    AssignmentTargetResolver targetResolver,
    NotificationService notifications,
    AuditService audit,
    TimeProvider clock) : IRequestHandler<UpdateAssignmentCommand, AssignmentDto>
{
    public async Task<AssignmentDto> Handle(UpdateAssignmentCommand request, CancellationToken cancellationToken)
    {
        var viewer = await viewerProvider.GetAsync(cancellationToken);
        var assignment = await db.Assignments
            .Include(candidate => candidate.Issue)!.ThenInclude(issue => issue!.Assignments)
            .FirstOrDefaultAsync(candidate => candidate.Id == request.AssignmentId, cancellationToken)
            ?? throw new NotFoundException("Assignment", request.AssignmentId);

        var issue = assignment.Issue
                    ?? throw new NotFoundException("Issue", assignment.IssueId);

        if (!IssueAccessPolicy.CanView(issue, viewer))
        {
            throw new ForbiddenException("You do not have permission to access this issue.");
        }

        if (!IssueAccessPolicy.CanAssign(issue, viewer))
        {
            throw new ForbiddenException("You are not allowed to modify assignments for this issue in its current state.");
        }

        if (!assignment.IsActive)
        {
            throw new BadRequestException("Closed assignments cannot be modified.");
        }

        var (department, staff) = await targetResolver.ResolveAsync(viewer, request.DepartmentId, request.AssignedToId, cancellationToken);
        var now = clock.GetUtcNow().UtcDateTime;

        var previousAssigneeId = issue.AssignedToId;
        var previousStatus = issue.Status;

        // When the assignment's target changes, close the old record and create a new one so history stays intact.
        var targetChanged = assignment.DepartmentId != department.Id || assignment.AssignedToId != staff.Id;
        IssueAssignment effectiveAssignment;

        if (targetChanged)
        {
            assignment.Deactivate(now);
            effectiveAssignment = IssueAssignment.Create(issue.Id, department.Id, staff.Id, viewer.UserId, request.Remarks, now);
            db.Assignments.Add(effectiveAssignment);
        }
        else
        {
            assignment.Update(department.Id, staff.Id, request.Remarks, now);
            effectiveAssignment = assignment;
        }

        issue.Assign(department.Id, staff.Id, viewer.UserId, request.Remarks, now);
        audit.Log(
            "issue.assignment_updated",
            "Issue",
            issue.Id,
            $"Assignment for {issue.ReferenceNumber} updated to {staff.FullName} ({department.Name}).");

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException("This issue was modified by someone else. Refresh the page and try again.");
        }

        var actorName = currentUser.Name ?? "A manager";
        if (previousAssigneeId != staff.Id)
        {
            notifications.Add(
                staff.Id,
                NotificationType.IssueAssigned,
                $"New issue assigned: {issue.ReferenceNumber}",
                $"{issue.Title} has been assigned to you by {actorName}.",
                issue.Id);

            if (previousAssigneeId is { } previousId && previousId != viewer.UserId)
            {
                notifications.Add(
                    previousId,
                    NotificationType.IssueStatusChanged,
                    $"Issue {issue.ReferenceNumber} reassigned",
                    $"Issue {issue.ReferenceNumber} has been reassigned to another staff member.",
                    issue.Id);
            }

            if (issue.ReporterId != viewer.UserId && (previousStatus is IssueStatus.Approved or IssueStatus.Reopened))
            {
                notifications.Add(
                    issue.ReporterId,
                    NotificationType.IssueAssigned,
                    $"Issue {issue.ReferenceNumber} assigned",
                    $"Your report has been assigned to {staff.FullName} ({department.Name}).",
                    issue.Id);
            }

            await db.SaveChangesAsync(cancellationToken);
            await notifications.DispatchAsync(cancellationToken);
        }

        var updated = await db.Assignments
            .AsNoTracking()
            .Where(candidate => candidate.Id == effectiveAssignment.Id)
            .Select(MappingExtensions.AssignmentProjection)
            .FirstAsync(cancellationToken);

        return updated;
    }
}
