using CivicPulse.Application.Common.Exceptions;
using CivicPulse.Application.Common.Interfaces;
using CivicPulse.Application.Common.Messaging;
using CivicPulse.Application.Common.Security;
using CivicPulse.Application.Common.Services;
using CivicPulse.Application.Dtos;
using CivicPulse.Domain.Entities;
using CivicPulse.Domain.Enums;
using CivicPulse.Domain.Security;
using Microsoft.EntityFrameworkCore;

namespace CivicPulse.Application.Features.Issues;

public sealed record AddIssueCommentCommand(Guid IssueId, string Body, bool IsInternal) : ICommand<IssueCommentDto>;

public sealed class AddIssueCommentCommandHandler(
    IAppDbContext db,
    ICurrentUser currentUser,
    IssueViewerProvider viewerProvider,
    NotificationService notifications,
    AuditService audit,
    TimeProvider clock) : IRequestHandler<AddIssueCommentCommand, IssueCommentDto>
{
    public async Task<IssueCommentDto> Handle(AddIssueCommentCommand request, CancellationToken cancellationToken)
    {
        var viewer = await viewerProvider.GetAsync(cancellationToken);
        var issue = await db.Issues.FirstOrDefaultAsync(candidate => candidate.Id == request.IssueId, cancellationToken)
                    ?? throw new NotFoundException("Issue", request.IssueId);

        if (!IssueAccessPolicy.CanView(issue, viewer))
        {
            throw new ForbiddenException("You do not have permission to access this issue.");
        }

        // Internal notes are staff-only: citizens can neither create them nor read them.
        if (request.IsInternal && !IssueAccessPolicy.CanViewInternalNotes(issue, viewer))
        {
            throw new ForbiddenException("Internal notes are restricted to staff members.");
        }

        if (!IssueAccessPolicy.CanComment(issue, viewer))
        {
            throw new ForbiddenException("You are not allowed to comment on this issue.");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var comment = IssueComment.Create(issue.Id, viewer.UserId, request.Body, request.IsInternal, now);
        db.Comments.Add(comment);

        var actorName = currentUser.Name ?? "A user";
        var snippet = NotificationText.Truncate(comment.Body.ReplaceLineEndings(" "), 180);
        var notified = new HashSet<Guid>();

        if (comment.IsInternal)
        {
            // Internal notes only ping the assigned staff member (if someone else wrote the note).
            if (issue.AssignedToId is { } assigneeId && assigneeId != viewer.UserId)
            {
                notifications.Add(assigneeId, NotificationType.InternalNote, $"New internal note on {issue.ReferenceNumber}", $"{actorName}: {snippet}", issue.Id);
            }
        }
        else
        {
            if (issue.ReporterId != viewer.UserId)
            {
                notified.Add(issue.ReporterId);
                notifications.Add(issue.ReporterId, NotificationType.IssueComment, $"New comment on {issue.ReferenceNumber}", $"{actorName}: {snippet}", issue.Id);
            }

            if (issue.AssignedToId is { } assigneeId && assigneeId != viewer.UserId && notified.Add(assigneeId))
            {
                notifications.Add(assigneeId, NotificationType.IssueComment, $"New comment on {issue.ReferenceNumber}", $"{actorName}: {snippet}", issue.Id);
            }
        }

        audit.Log(
            comment.IsInternal ? "issue.internal_note_added" : "issue.comment_added",
            "Issue",
            issue.Id,
            $"{(comment.IsInternal ? "Internal note" : "Comment")} added to {issue.ReferenceNumber}.");

        await db.SaveChangesAsync(cancellationToken);
        await notifications.DispatchAsync(cancellationToken);

        return new IssueCommentDto(comment.Id, comment.AuthorId, actorName, viewer.Role, comment.Body, comment.IsInternal, comment.CreatedAt);
    }
}
