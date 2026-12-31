using CivicPulse.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CivicPulse.Infrastructure.Persistence.Configurations;

public sealed class IssueConfiguration : IEntityTypeConfiguration<Issue>
{
    public void Configure(EntityTypeBuilder<Issue> builder)
    {
        builder.ToTable("Issues");
        builder.HasKey(issue => issue.Id);

        builder.Property(issue => issue.ReferenceNumber).HasMaxLength(32).IsRequired();
        builder.Property(issue => issue.Title).HasMaxLength(Issue.TitleMaxLength).IsRequired();
        builder.Property(issue => issue.Description).HasMaxLength(Issue.DescriptionMaxLength).IsRequired();
        builder.Property(issue => issue.Address).HasMaxLength(Issue.AddressMaxLength).IsRequired();
        builder.Property(issue => issue.Priority).HasConversion<int>().IsRequired();
        builder.Property(issue => issue.Status).HasConversion<int>().IsRequired();
        builder.Property(issue => issue.Latitude).IsRequired();
        builder.Property(issue => issue.Longitude).IsRequired();
        builder.Property(issue => issue.CreatedAt).IsRequired();
        builder.Property(issue => issue.UpdatedAt).IsRequired();
        builder.Property(issue => issue.Version).IsConcurrencyToken().IsRequired();

        builder.HasOne(issue => issue.Category)
            .WithMany()
            .HasForeignKey(issue => issue.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(issue => issue.Reporter)
            .WithMany()
            .HasForeignKey(issue => issue.ReporterId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(issue => issue.Department)
            .WithMany()
            .HasForeignKey(issue => issue.DepartmentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(issue => issue.AssignedTo)
            .WithMany()
            .HasForeignKey(issue => issue.AssignedToId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(issue => issue.Images)
            .WithOne(image => image.Issue)
            .HasForeignKey(image => image.IssueId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(issue => issue.Assignments)
            .WithOne(assignment => assignment.Issue)
            .HasForeignKey(assignment => assignment.IssueId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(issue => issue.StatusHistory)
            .WithOne(history => history.Issue)
            .HasForeignKey(history => history.IssueId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(issue => issue.Comments)
            .WithOne(comment => comment.Issue)
            .HasForeignKey(comment => comment.IssueId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(issue => issue.ReferenceNumber).IsUnique();
        builder.HasIndex(issue => issue.Status);
        builder.HasIndex(issue => new { issue.CategoryId, issue.CreatedAt });
        builder.HasIndex(issue => new { issue.DepartmentId, issue.Status });
        builder.HasIndex(issue => new { issue.AssignedToId, issue.Status });
        builder.HasIndex(issue => new { issue.ReporterId, issue.CreatedAt });
        builder.HasIndex(issue => issue.CreatedAt);
        builder.HasIndex(issue => new { issue.Latitude, issue.Longitude });
    }
}

public sealed class IssueImageConfiguration : IEntityTypeConfiguration<IssueImage>
{
    public void Configure(EntityTypeBuilder<IssueImage> builder)
    {
        builder.ToTable("IssueImages");
        builder.HasKey(image => image.Id);

        builder.Property(image => image.StoredFileName).HasMaxLength(300).IsRequired();
        builder.Property(image => image.OriginalFileName).HasMaxLength(200).IsRequired();
        builder.Property(image => image.ContentType).HasMaxLength(100).IsRequired();
        builder.Property(image => image.SizeBytes).IsRequired();
        builder.Property(image => image.CreatedAt).IsRequired();

        builder.HasOne(image => image.UploadedBy)
            .WithMany()
            .HasForeignKey(image => image.UploadedById)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(image => image.IssueId);
    }
}

public sealed class IssueAssignmentConfiguration : IEntityTypeConfiguration<IssueAssignment>
{
    public void Configure(EntityTypeBuilder<IssueAssignment> builder)
    {
        builder.ToTable("IssueAssignments");
        builder.HasKey(assignment => assignment.Id);

        builder.Property(assignment => assignment.Remarks).HasMaxLength(IssueAssignment.RemarksMaxLength).IsRequired();
        builder.Property(assignment => assignment.AssignedAt).IsRequired();
        builder.Property(assignment => assignment.UpdatedAt).IsRequired();
        builder.Property(assignment => assignment.IsActive).IsRequired();

        builder.HasOne(assignment => assignment.Department)
            .WithMany()
            .HasForeignKey(assignment => assignment.DepartmentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(assignment => assignment.AssignedTo)
            .WithMany()
            .HasForeignKey(assignment => assignment.AssignedToId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(assignment => assignment.AssignedBy)
            .WithMany()
            .HasForeignKey(assignment => assignment.AssignedById)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(assignment => new { assignment.IssueId, assignment.IsActive });
        builder.HasIndex(assignment => new { assignment.AssignedToId, assignment.IsActive });
        builder.HasIndex(assignment => new { assignment.DepartmentId, assignment.IsActive });
    }
}

public sealed class IssueStatusHistoryConfiguration : IEntityTypeConfiguration<IssueStatusHistory>
{
    public void Configure(EntityTypeBuilder<IssueStatusHistory> builder)
    {
        builder.ToTable("IssueStatusHistory");
        builder.HasKey(history => history.Id);

        builder.Property(history => history.FromStatus).HasConversion<int?>();
        builder.Property(history => history.ToStatus).HasConversion<int>().IsRequired();
        builder.Property(history => history.ChangedAt).IsRequired();
        builder.Property(history => history.Remarks).HasMaxLength(IssueStatusHistory.RemarksMaxLength);

        builder.HasOne(history => history.ChangedBy)
            .WithMany()
            .HasForeignKey(history => history.ChangedById)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(history => new { history.IssueId, history.ChangedAt });
        builder.HasIndex(history => history.ChangedById);
    }
}

public sealed class IssueCommentConfiguration : IEntityTypeConfiguration<IssueComment>
{
    public void Configure(EntityTypeBuilder<IssueComment> builder)
    {
        builder.ToTable("IssueComments");
        builder.HasKey(comment => comment.Id);

        builder.Property(comment => comment.Body).HasMaxLength(IssueComment.BodyMaxLength).IsRequired();
        builder.Property(comment => comment.IsInternal).IsRequired();
        builder.Property(comment => comment.CreatedAt).IsRequired();
        builder.Property(comment => comment.UpdatedAt).IsRequired();

        builder.HasOne(comment => comment.Author)
            .WithMany()
            .HasForeignKey(comment => comment.AuthorId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(comment => new { comment.IssueId, comment.CreatedAt });
    }
}

public sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable("Notifications");
        builder.HasKey(notification => notification.Id);

        builder.Property(notification => notification.Type).HasConversion<int>().IsRequired();
        builder.Property(notification => notification.Title).HasMaxLength(Notification.TitleMaxLength).IsRequired();
        builder.Property(notification => notification.Message).HasMaxLength(Notification.MessageMaxLength).IsRequired();
        builder.Property(notification => notification.IsRead).IsRequired();
        builder.Property(notification => notification.CreatedAt).IsRequired();

        builder.HasOne(notification => notification.User)
            .WithMany()
            .HasForeignKey(notification => notification.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(notification => notification.Issue)
            .WithMany()
            .HasForeignKey(notification => notification.IssueId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(notification => new { notification.UserId, notification.IsRead, notification.CreatedAt });
        builder.HasIndex(notification => new { notification.UserId, notification.CreatedAt });
    }
}
