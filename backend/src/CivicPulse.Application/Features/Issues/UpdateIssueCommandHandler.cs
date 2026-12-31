using CivicPulse.Application.Common.Exceptions;
using CivicPulse.Application.Common.Interfaces;
using CivicPulse.Application.Common.Mapping;
using CivicPulse.Application.Common.Messaging;
using CivicPulse.Application.Common.Security;
using CivicPulse.Application.Common.Services;
using CivicPulse.Application.Dtos;
using Microsoft.EntityFrameworkCore;

namespace CivicPulse.Application.Features.Issues;

public sealed class UpdateIssueCommandHandler(
    IAppDbContext db,
    IssueViewerProvider viewerProvider,
    AuditService audit,
    ISettingsService settings,
    TimeProvider clock) : IRequestHandler<UpdateIssueCommand, IssueDetailDto>
{
    public async Task<IssueDetailDto> Handle(UpdateIssueCommand request, CancellationToken cancellationToken)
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

        if (!IssueAccessPolicy.CanEditDetails(issue, viewer))
        {
            throw new ForbiddenException("Only the reporter can edit an issue, and only while it is still awaiting review.");
        }

        var categoryExists = await db.Categories
            .AnyAsync(category => category.Id == request.CategoryId && category.IsActive, cancellationToken);
        if (!categoryExists)
        {
            throw new BadRequestException("The selected category does not exist or is no longer active.");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        issue.UpdateDetails(request.Title, request.Description, request.CategoryId, request.Priority, now);

        audit.Log("issue.updated", "Issue", issue.Id, $"Issue {issue.ReferenceNumber} details updated by the reporter.");

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException("This issue was modified by someone else. Refresh the page and try again.");
        }

        var updated = await db.Issues
            .AsNoTracking()
            .WithDetails()
            .FirstAsync(candidate => candidate.Id == issue.Id, cancellationToken);
        var policy = await settings.GetIssuePolicySettingsAsync(cancellationToken);
        return updated.ToDetailDto(viewer, now, policy.ReopenWindowDays);
    }
}

public sealed record UpdateIssueCommand(
    Guid IssueId,
    string Title,
    string Description,
    Guid CategoryId,
    Domain.Enums.IssuePriority Priority) : ICommand<IssueDetailDto>;
