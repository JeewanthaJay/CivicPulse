using CivicPulse.Domain.Entities;
using CivicPulse.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CivicPulse.Infrastructure.Persistence.Configurations;

public sealed class ApplicationUserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> builder)
    {
        builder.Property(user => user.FirstName).HasMaxLength(ApplicationUser.NameMaxLength).IsRequired();
        builder.Property(user => user.LastName).HasMaxLength(ApplicationUser.NameMaxLength).IsRequired();
        builder.Property(user => user.IsActive).IsRequired().HasDefaultValue(true);
        builder.Property(user => user.CreatedAt).IsRequired();
        builder.Property(user => user.UpdatedAt).IsRequired();

        builder.HasOne(user => user.Department)
            .WithMany()
            .HasForeignKey(user => user.DepartmentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(user => user.DepartmentId);
        builder.HasIndex(user => user.IsActive);
    }
}

public sealed class DepartmentConfiguration : IEntityTypeConfiguration<Department>
{
    public void Configure(EntityTypeBuilder<Department> builder)
    {
        builder.ToTable("Departments");
        builder.HasKey(department => department.Id);

        builder.Property(department => department.Name).HasMaxLength(Department.NameMaxLength).IsRequired();
        builder.Property(department => department.Code).HasMaxLength(Department.CodeMaxLength).IsRequired();
        builder.Property(department => department.Description).HasMaxLength(500).IsRequired();
        builder.Property(department => department.ContactEmail).HasMaxLength(256).IsRequired();
        builder.Property(department => department.ContactPhone).HasMaxLength(30).IsRequired();
        builder.Property(department => department.IsActive).IsRequired();
        builder.Property(department => department.CreatedAt).IsRequired();
        builder.Property(department => department.UpdatedAt).IsRequired();

        builder.HasIndex(department => department.Name).IsUnique();
        builder.HasIndex(department => department.Code).IsUnique();
    }
}

public sealed class IssueCategoryConfiguration : IEntityTypeConfiguration<IssueCategory>
{
    public void Configure(EntityTypeBuilder<IssueCategory> builder)
    {
        builder.ToTable("IssueCategories");
        builder.HasKey(category => category.Id);

        builder.Property(category => category.Name).HasMaxLength(IssueCategory.NameMaxLength).IsRequired();
        builder.Property(category => category.Description).HasMaxLength(500).IsRequired();
        builder.Property(category => category.IsActive).IsRequired();
        builder.Property(category => category.CreatedAt).IsRequired();
        builder.Property(category => category.UpdatedAt).IsRequired();

        builder.HasIndex(category => category.Name).IsUnique();
    }
}

public sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("RefreshTokens");
        builder.HasKey(token => token.Id);

        builder.Property(token => token.TokenHash).HasMaxLength(RefreshToken.TokenHashLength).IsRequired();
        builder.Property(token => token.FamilyId).IsRequired();
        builder.Property(token => token.CreatedAt).IsRequired();
        builder.Property(token => token.ExpiresAt).IsRequired();
        builder.Property(token => token.CreatedByIp).HasMaxLength(64);
        builder.Property(token => token.RevokedReason).HasMaxLength(100);
        builder.Property(token => token.ReplacedByTokenHash).HasMaxLength(RefreshToken.TokenHashLength);

        // Concurrency token: two concurrent rotations of the same token cannot both succeed.
        builder.Property(token => token.RevokedAt).IsConcurrencyToken();

        builder.HasOne(token => token.User)
            .WithMany()
            .HasForeignKey(token => token.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(token => token.TokenHash).IsUnique();
        builder.HasIndex(token => token.FamilyId);
        builder.HasIndex(token => new { token.UserId, token.ExpiresAt });
    }
}

public sealed class SystemSettingConfiguration : IEntityTypeConfiguration<SystemSetting>
{
    public void Configure(EntityTypeBuilder<SystemSetting> builder)
    {
        builder.ToTable("SystemSettings");
        builder.HasKey(setting => setting.Key);

        builder.Property(setting => setting.Key).HasMaxLength(SystemSetting.KeyMaxLength);
        builder.Property(setting => setting.Value).HasMaxLength(SystemSetting.ValueMaxLength).IsRequired();
        builder.Property(setting => setting.Description).HasMaxLength(300).IsRequired();
        builder.Property(setting => setting.UpdatedAt).IsRequired();
    }
}

public sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        builder.ToTable("AuditLogs");
        builder.HasKey(log => log.Id);

        builder.Property(log => log.UserName).HasMaxLength(256).IsRequired();
        builder.Property(log => log.Action).HasMaxLength(100).IsRequired();
        builder.Property(log => log.EntityType).HasMaxLength(100).IsRequired();
        builder.Property(log => log.Details).HasMaxLength(2000).IsRequired();
        builder.Property(log => log.IpAddress).HasMaxLength(64);
        builder.Property(log => log.CreatedAt).IsRequired();

        // UserId is intentionally not a foreign key: audit records must survive account removal.
        builder.HasIndex(log => log.CreatedAt);
        builder.HasIndex(log => log.Action);
        builder.HasIndex(log => new { log.EntityType, log.EntityId });
    }
}

internal sealed class ReferenceCounterConfiguration : IEntityTypeConfiguration<ReferenceCounter>
{
    public void Configure(EntityTypeBuilder<ReferenceCounter> builder)
    {
        builder.ToTable("IssueReferenceCounters");
        builder.HasKey(counter => counter.Year);
        builder.Property(counter => counter.Year).ValueGeneratedNever();
        builder.Property(counter => counter.LastValue).IsRequired();
    }
}
