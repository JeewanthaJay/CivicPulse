using CivicPulse.Application.Common.Interfaces;
using CivicPulse.Domain.Entities;
using CivicPulse.Infrastructure.Persistence.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace CivicPulse.Infrastructure.Persistence;

/// <summary>
/// EF Core unit of work. Identity tables are provided by <see cref="IdentityDbContext{TUser, TRole, TKey}"/>;
/// domain aggregates are configured through <c>IEntityTypeConfiguration</c> classes in this assembly.
/// </summary>
public class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options), IAppDbContext
{
    public DbSet<Issue> Issues => Set<Issue>();
    public DbSet<IssueCategory> Categories => Set<IssueCategory>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<IssueImage> IssueImages => Set<IssueImage>();
    public DbSet<IssueAssignment> Assignments => Set<IssueAssignment>();
    public DbSet<IssueStatusHistory> StatusHistory => Set<IssueStatusHistory>();
    public DbSet<IssueComment> Comments => Set<IssueComment>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();

    internal DbSet<ReferenceCounter> ReferenceCounters => Set<ReferenceCounter>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }

    public async Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default) =>
        await Database.BeginTransactionAsync(cancellationToken);

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        MarkNewStatusHistoryEntriesAsAdded();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        MarkNewStatusHistoryEntriesAsAdded();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>
    /// Status history rows are immutable and are created with a client-side Guid key. When a new entry is appended
    /// to the <c>StatusHistory</c> collection of an already-tracked <see cref="Issue"/>, EF Core sees a non-default
    /// key and assumes the row already exists (Modified). Re-classifying those entries as Added guarantees an INSERT.
    /// </summary>
    private void MarkNewStatusHistoryEntriesAsAdded()
    {
        foreach (var entry in ChangeTracker.Entries<IssueStatusHistory>())
        {
            if (entry.State == EntityState.Modified)
            {
                entry.State = EntityState.Added;
            }
        }
    }
}
