using CivicPulse.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace CivicPulse.Application.Common.Interfaces;

/// <summary>
/// Persistence boundary owned by the application layer and implemented by the EF Core DbContext.
/// Exposes aggregate sets so handlers can compose explicit, provider-agnostic queries.
/// </summary>
public interface IAppDbContext
{
    DbSet<Issue> Issues { get; }
    DbSet<IssueCategory> Categories { get; }
    DbSet<Department> Departments { get; }
    DbSet<IssueImage> IssueImages { get; }
    DbSet<IssueAssignment> Assignments { get; }
    DbSet<IssueStatusHistory> StatusHistory { get; }
    DbSet<IssueComment> Comments { get; }
    DbSet<Notification> Notifications { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<AuditLog> AuditLogs { get; }
    DbSet<SystemSetting> SystemSettings { get; }
    DbSet<ApplicationUser> Users { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default);
}
