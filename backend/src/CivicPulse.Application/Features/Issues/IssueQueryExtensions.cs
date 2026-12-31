using CivicPulse.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CivicPulse.Application.Features.Issues;

internal static class IssueQueryExtensions
{
    /// <summary>Loads everything needed to build an <c>IssueDetailDto</c> (only one collection navigation, so a single query stays efficient).</summary>
    public static IQueryable<Issue> WithDetails(this IQueryable<Issue> query) =>
        query
            .Include(issue => issue.Category)
            .Include(issue => issue.Reporter)
            .Include(issue => issue.Department)
            .Include(issue => issue.AssignedTo)
            .Include(issue => issue.Images);
}
