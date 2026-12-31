using CivicPulse.Application.Common.Exceptions;
using CivicPulse.Application.Common.Interfaces;
using CivicPulse.Application.Common.Mapping;
using CivicPulse.Application.Common.Messaging;
using CivicPulse.Application.Common.Security;
using CivicPulse.Application.Common.Services;
using CivicPulse.Application.Dtos;
using CivicPulse.Domain.Entities;
using CivicPulse.Domain.Enums;
using CivicPulse.Domain.Security;
using CivicPulse.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace CivicPulse.Application.Features.Issues;

public sealed class CreateIssueCommandHandler(
    IAppDbContext db,
    IssueViewerProvider viewerProvider,
    IReferenceNumberGenerator referenceNumbers,
    DuplicateDetectionService duplicateDetection,
    NotificationService notifications,
    AuditService audit,
    ISettingsService settings,
    TimeProvider clock) : IRequestHandler<CreateIssueRequest, CreateIssueResult>
{
    public async Task<CreateIssueResult> Handle(CreateIssueRequest request, CancellationToken cancellationToken)
    {
        var viewer = await viewerProvider.GetAsync(cancellationToken);

        var categoryExists = await db.Categories
            .AnyAsync(category => category.Id == request.CategoryId && category.IsActive, cancellationToken);
        if (!categoryExists)
        {
            throw new BadRequestException("The selected category does not exist or is no longer active.");
        }

        var coordinate = new GeoCoordinate(request.Latitude, request.Longitude);
        var now = clock.GetUtcNow().UtcDateTime;

        // Reference generation, issue insert and duplicate lookup run in one transaction so reference numbers
        // are never consumed for reports that fail to persist.
        await using var transaction = await db.BeginTransactionAsync(cancellationToken);

        var referenceNumber = await referenceNumbers.NextAsync(now.Year, cancellationToken);
        var issue = Issue.Create(
            referenceNumber,
            request.Title,
            request.Description,
            request.CategoryId,
            request.Priority,
            coordinate,
            request.Address,
            viewer.UserId,
            now);

        db.Issues.Add(issue);

        // Duplicate detection is advisory only: candidates are reported back for human review, never merged automatically.
        var candidates = await duplicateDetection.FindCandidatesAsync(
            issue.CategoryId,
            coordinate,
            issue.Title,
            issue.Description,
            excludeIssueId: null,
            now,
            cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await notifications.AddToRolesAsync(
            AppRoles.Triage,
            NotificationType.IssueSubmitted,
            "New issue reported",
            $"Issue {issue.ReferenceNumber} ({issue.Title}) is awaiting review.",
            issue.Id,
            cancellationToken);
        audit.Log(
            "issue.created",
            "Issue",
            issue.Id,
            $"Issue {issue.ReferenceNumber} reported with priority {issue.Priority}; {candidates.Count} possible duplicate(s) flagged.");

        await db.SaveChangesAsync(cancellationToken);
        await notifications.DispatchAsync(cancellationToken);

        var created = await db.Issues
            .AsNoTracking()
            .WithDetails()
            .FirstAsync(candidate => candidate.Id == issue.Id, cancellationToken);

        var policy = await settings.GetIssuePolicySettingsAsync(cancellationToken);
        return new CreateIssueResult(created.ToDetailDto(viewer, now, policy.ReopenWindowDays), candidates);
    }
}
