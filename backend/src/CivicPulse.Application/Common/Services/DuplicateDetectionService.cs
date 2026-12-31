using CivicPulse.Application.Common.Interfaces;
using CivicPulse.Application.Dtos;
using CivicPulse.Domain.Enums;
using CivicPulse.Domain.Services;
using CivicPulse.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace CivicPulse.Application.Common.Services;

/// <summary>
/// Finds possible duplicate reports among active issues using configurable distance and text-similarity thresholds.
/// Candidates are only ever suggested for human review; nothing is merged automatically.
/// </summary>
public sealed class DuplicateDetectionService(IAppDbContext db, ISettingsService settings)
{
    private static readonly IssueStatus[] ActiveStatuses =
    [
        IssueStatus.Submitted,
        IssueStatus.UnderReview,
        IssueStatus.Approved,
        IssueStatus.Assigned,
        IssueStatus.InProgress,
        IssueStatus.Reopened
    ];

    public async Task<IReadOnlyList<DuplicateCandidateDto>> FindCandidatesAsync(
        Guid categoryId,
        GeoCoordinate coordinate,
        string title,
        string description,
        Guid? excludeIssueId,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        var options = await settings.GetDuplicateDetectionSettingsAsync(cancellationToken);
        if (options.MaxCandidates <= 0 || options.MaxDistanceMeters <= 0 || options.MinTextSimilarity <= 0)
        {
            return [];
        }

        var (minLat, maxLat, minLon, maxLon) = GeoMath.BoundingBox(coordinate, options.MaxDistanceMeters);
        var createdSince = nowUtc.AddDays(-options.CandidateWindowDays);
        // MinLon > MaxLon signals a box that wraps around the antimeridian (±180° longitude).
        var wrapsAntimeridian = minLon > maxLon;

        var candidates = await db.Issues
            .AsNoTracking()
            .Where(issue => issue.CategoryId == categoryId
                            && (excludeIssueId == null || issue.Id != excludeIssueId)
                            && ActiveStatuses.Contains(issue.Status)
                            && issue.CreatedAt >= createdSince
                            && issue.Latitude >= minLat && issue.Latitude <= maxLat
                            && (wrapsAntimeridian
                                ? issue.Longitude >= minLon || issue.Longitude <= maxLon
                                : issue.Longitude >= minLon && issue.Longitude <= maxLon))
            .Select(issue => new
            {
                issue.Id,
                issue.ReferenceNumber,
                issue.Title,
                issue.Description,
                issue.Status,
                issue.CreatedAt,
                issue.Latitude,
                issue.Longitude,
                issue.Address
            })
            .ToListAsync(cancellationToken);

        var results = new List<DuplicateCandidateDto>();
        foreach (var candidate in candidates)
        {
            var distance = GeoMath.DistanceMeters(coordinate, new GeoCoordinate(candidate.Latitude, candidate.Longitude));
            if (distance > options.MaxDistanceMeters)
            {
                continue;
            }

            var similarity = TextSimilarity.ScoreIssue(title, description, candidate.Title, candidate.Description);
            if (similarity < options.MinTextSimilarity)
            {
                continue;
            }

            results.Add(new DuplicateCandidateDto(
                candidate.Id,
                candidate.ReferenceNumber,
                candidate.Title,
                candidate.Status,
                candidate.CreatedAt,
                Math.Round(distance, 1),
                Math.Round(similarity, 3),
                candidate.Address));
        }

        return results
            .OrderByDescending(candidate => candidate.SimilarityScore)
            .ThenBy(candidate => candidate.DistanceMeters)
            .Take(options.MaxCandidates)
            .ToList();
    }
}
