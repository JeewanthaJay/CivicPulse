using CivicPulse.Domain.Entities;
using CivicPulse.Domain.Enums;
using CivicPulse.Domain.Exceptions;
using CivicPulse.UnitTests.Infrastructure;

namespace CivicPulse.UnitTests;

public sealed class OtherEntitiesTests
{
    [Fact]
    public void IssueAssignment_lifecycle_tracks_active_state_and_history_fields()
    {
        var issueId = Guid.NewGuid();
        var createdAt = DomainFixtures.Now;
        var assignment = IssueAssignment.Create(
            issueId,
            DomainFixtures.DepartmentId,
            DomainFixtures.StaffId,
            DomainFixtures.ManagerId,
            "  Please handle this week  ",
            createdAt);

        Assert.NotEqual(Guid.Empty, assignment.Id);
        Assert.Equal(issueId, assignment.IssueId);
        Assert.Equal(DomainFixtures.DepartmentId, assignment.DepartmentId);
        Assert.Equal(DomainFixtures.StaffId, assignment.AssignedToId);
        Assert.Equal(DomainFixtures.ManagerId, assignment.AssignedById);
        Assert.Equal("Please handle this week", assignment.Remarks);
        Assert.Equal(createdAt, assignment.AssignedAt);
        Assert.Equal(createdAt, assignment.UpdatedAt);
        Assert.True(assignment.IsActive);
        Assert.Null(assignment.EndedAt);

        // Remarks-only update keeps identity and creation time.
        var updatedAt = createdAt.AddHours(1);
        assignment.Update(DomainFixtures.DepartmentId, DomainFixtures.SecondStaffId, "  Reassigned to Sara  ", updatedAt);
        Assert.Equal(DomainFixtures.SecondStaffId, assignment.AssignedToId);
        Assert.Equal("Reassigned to Sara", assignment.Remarks);
        Assert.Equal(createdAt, assignment.AssignedAt);
        Assert.Equal(updatedAt, assignment.UpdatedAt);
        Assert.True(assignment.IsActive);
        Assert.Null(assignment.EndedAt);

        // Deactivation closes the record once; repeated calls are idempotent.
        var endedAt = updatedAt.AddHours(2);
        assignment.Deactivate(endedAt);
        Assert.False(assignment.IsActive);
        Assert.Equal(endedAt, assignment.EndedAt);
        Assert.Equal(endedAt, assignment.UpdatedAt);
        assignment.Deactivate(endedAt.AddHours(5));
        Assert.Equal(endedAt, assignment.EndedAt);
        Assert.Equal(endedAt, assignment.UpdatedAt);

        // Closed records can never be reopened or edited.
        var closed = Assert.Throws<DomainException>(() => assignment.Update(DomainFixtures.DepartmentId, DomainFixtures.StaffId, "Changing history", endedAt.AddHours(6)));
        Assert.Contains("closed assignment", closed.Message);
        Assert.Equal(DomainFixtures.SecondStaffId, assignment.AssignedToId);
        Assert.Equal("Reassigned to Sara", assignment.Remarks);
    }

    [Fact]
    public void IssueAssignment_validates_identifiers_and_remark_length()
    {
        Assert.Throws<DomainException>(() => IssueAssignment.Create(Guid.Empty, DomainFixtures.DepartmentId, DomainFixtures.StaffId, DomainFixtures.ManagerId, null, DomainFixtures.Now));
        Assert.Throws<DomainException>(() => IssueAssignment.Create(Guid.NewGuid(), Guid.Empty, DomainFixtures.StaffId, DomainFixtures.ManagerId, null, DomainFixtures.Now));
        Assert.Throws<DomainException>(() => IssueAssignment.Create(Guid.NewGuid(), DomainFixtures.DepartmentId, Guid.Empty, DomainFixtures.ManagerId, null, DomainFixtures.Now));
        Assert.Throws<DomainException>(() => IssueAssignment.Create(Guid.NewGuid(), DomainFixtures.DepartmentId, DomainFixtures.StaffId, Guid.Empty, null, DomainFixtures.Now));

        // Blank remarks are stored as an empty string, and the maximum length is enforced after trimming.
        Assert.Equal(string.Empty, IssueAssignment.Create(Guid.NewGuid(), DomainFixtures.DepartmentId, DomainFixtures.StaffId, DomainFixtures.ManagerId, "   ", DomainFixtures.Now).Remarks);
        var max = IssueAssignment.Create(Guid.NewGuid(), DomainFixtures.DepartmentId, DomainFixtures.StaffId, DomainFixtures.ManagerId, " " + new string('r', 1000) + " ", DomainFixtures.Now);
        Assert.Equal(1000, max.Remarks.Length);

        var tooLong = Assert.Throws<DomainException>(() => IssueAssignment.Create(Guid.NewGuid(), DomainFixtures.DepartmentId, DomainFixtures.StaffId, DomainFixtures.ManagerId, new string('r', 1001), DomainFixtures.Now));
        Assert.Contains("1000", tooLong.Message);
        var exception = Assert.Throws<DomainException>(() => max.Update(Guid.Empty, DomainFixtures.StaffId, null, DomainFixtures.Now));
        Assert.Contains("required", exception.Message);
        Assert.Throws<DomainException>(() => max.Update(DomainFixtures.DepartmentId, Guid.Empty, null, DomainFixtures.Now));
        Assert.Throws<DomainException>(() => max.Update(DomainFixtures.DepartmentId, DomainFixtures.StaffId, new string('r', 1001), DomainFixtures.Now));
        Assert.Equal(1000, max.Remarks.Length);
    }

    [Fact]
    public void IssueComment_trims_body_keeps_internal_flag_and_validates_length()
    {
        var issueId = Guid.NewGuid();
        var authorId = Guid.NewGuid();
        var comment = IssueComment.Create(issueId, authorId, "  Crew has been dispatched.  ", isInternal: true, DomainFixtures.Now);

        Assert.NotEqual(Guid.Empty, comment.Id);
        Assert.Equal(issueId, comment.IssueId);
        Assert.Equal(authorId, comment.AuthorId);
        Assert.Equal("Crew has been dispatched.", comment.Body);
        Assert.True(comment.IsInternal);
        Assert.Equal(DomainFixtures.Now, comment.CreatedAt);
        Assert.Equal(DomainFixtures.Now, comment.UpdatedAt);

        var publicComment = IssueComment.Create(issueId, authorId, new string('c', 2000), isInternal: false, DomainFixtures.Now);
        Assert.False(publicComment.IsInternal);
        Assert.Equal(2000, publicComment.Body.Length);

        Assert.Throws<DomainException>(() => IssueComment.Create(Guid.Empty, authorId, "Valid body", false, DomainFixtures.Now));
        Assert.Throws<DomainException>(() => IssueComment.Create(issueId, Guid.Empty, "Valid body", false, DomainFixtures.Now));
        Assert.Contains("between 1 and 2000", Assert.Throws<DomainException>(() => IssueComment.Create(issueId, authorId, "   ", false, DomainFixtures.Now)).Message);
        Assert.Throws<DomainException>(() => IssueComment.Create(issueId, authorId, new string('c', 2001), false, DomainFixtures.Now));
        Assert.Throws<DomainException>(() => IssueComment.Create(issueId, authorId, null!, false, DomainFixtures.Now));
    }

    [Fact]
    public void Notification_starts_unread_and_can_only_be_marked_read_once()
    {
        var userId = Guid.NewGuid();
        var issueId = Guid.NewGuid();
        var notification = Notification.Create(userId, NotificationType.IssueAssigned, "  New issue assigned  ", "  Your report has been assigned.  ", issueId, DomainFixtures.Now);

        Assert.Equal(userId, notification.UserId);
        Assert.Equal(NotificationType.IssueAssigned, notification.Type);
        Assert.Equal("New issue assigned", notification.Title);
        Assert.Equal("Your report has been assigned.", notification.Message);
        Assert.Equal(issueId, notification.IssueId);
        Assert.False(notification.IsRead);
        Assert.Null(notification.ReadAt);
        Assert.Equal(DomainFixtures.Now, notification.CreatedAt);

        var readAt = DomainFixtures.Now.AddMinutes(5);
        Assert.True(notification.MarkRead(readAt));
        Assert.True(notification.IsRead);
        Assert.Equal(readAt, notification.ReadAt);
        Assert.False(notification.MarkRead(readAt.AddHours(1)));
        Assert.Equal(readAt, notification.ReadAt);

        // Issue id is optional for system-style notifications.
        var general = Notification.Create(userId, NotificationType.IssueStatusChanged, "Title", "Message", null, DomainFixtures.Now);
        Assert.Null(general.IssueId);
        Assert.False(general.IsRead);
    }

    [Fact]
    public void Notification_validates_recipient_title_and_message()
    {
        var userId = Guid.NewGuid();
        Assert.Throws<DomainException>(() => Notification.Create(Guid.Empty, NotificationType.IssueAssigned, "Title", "Message", null, DomainFixtures.Now));
        Assert.Throws<DomainException>(() => Notification.Create(userId, NotificationType.IssueAssigned, "  ", "Message", null, DomainFixtures.Now));
        Assert.Throws<DomainException>(() => Notification.Create(userId, NotificationType.IssueAssigned, new string('t', 161), "Message", null, DomainFixtures.Now));
        Assert.Throws<DomainException>(() => Notification.Create(userId, NotificationType.IssueAssigned, "Title", "", null, DomainFixtures.Now));
        Assert.Throws<DomainException>(() => Notification.Create(userId, NotificationType.IssueAssigned, "Title", new string('m', 601), null, DomainFixtures.Now));

        var max = Notification.Create(userId, NotificationType.IssueStatusChanged, new string('t', 160), new string('m', 600), null, DomainFixtures.Now);
        Assert.Equal(160, max.Title.Length);
        Assert.Equal(600, max.Message.Length);
    }

    [Fact]
    public void RefreshToken_validates_creation_inputs_and_tracks_expiry()
    {
        var userId = Guid.NewGuid();
        var familyId = Guid.NewGuid();
        var hash = new string('a', RefreshToken.TokenHashLength);
        var expiresAt = DomainFixtures.Now.AddDays(7);

        var token = RefreshToken.Create(userId, hash, familyId, DomainFixtures.Now, expiresAt, "203.0.113.10");
        Assert.Equal(userId, token.UserId);
        Assert.Equal(familyId, token.FamilyId);
        Assert.Equal(hash, token.TokenHash);
        Assert.Equal(DomainFixtures.Now, token.CreatedAt);
        Assert.Equal(expiresAt, token.ExpiresAt);
        Assert.Equal("203.0.113.10", token.CreatedByIp);
        Assert.Null(token.RevokedAt);
        Assert.True(token.IsActive(DomainFixtures.Now));
        Assert.True(token.IsActive(expiresAt.AddSeconds(-1)));
        // Expiry is exclusive: at the expiry instant the token is no longer active.
        Assert.False(token.IsActive(expiresAt));
        Assert.False(token.IsActive(expiresAt.AddDays(1)));

        Assert.Throws<DomainException>(() => RefreshToken.Create(Guid.Empty, hash, familyId, DomainFixtures.Now, expiresAt, null));
        Assert.Throws<DomainException>(() => RefreshToken.Create(userId, hash, Guid.Empty, DomainFixtures.Now, expiresAt, null));
        Assert.Throws<DomainException>(() => RefreshToken.Create(userId, "", familyId, DomainFixtures.Now, expiresAt, null));
        Assert.Throws<DomainException>(() => RefreshToken.Create(userId, new string('a', 63), familyId, DomainFixtures.Now, expiresAt, null));
        Assert.Throws<DomainException>(() => RefreshToken.Create(userId, new string('a', 65), familyId, DomainFixtures.Now, expiresAt, null));
        Assert.Throws<DomainException>(() => RefreshToken.Create(userId, hash, familyId, DomainFixtures.Now, DomainFixtures.Now, null));
        Assert.Throws<DomainException>(() => RefreshToken.Create(userId, hash, familyId, DomainFixtures.Now, DomainFixtures.Now.AddSeconds(-1), null));
    }

    [Fact]
    public void RefreshToken_revocation_is_recorded_once_and_never_overwritten()
    {
        var token = RefreshToken.Create(Guid.NewGuid(), new string('b', 64), Guid.NewGuid(), DomainFixtures.Now, DomainFixtures.Now.AddDays(7), null);
        var replacement = new string('c', 64);
        var revokedAt = DomainFixtures.Now.AddHours(2);

        token.Revoke(revokedAt, "rotated", replacement);
        Assert.Equal(revokedAt, token.RevokedAt);
        Assert.Equal("rotated", token.RevokedReason);
        Assert.Equal(replacement, token.ReplacedByTokenHash);
        Assert.False(token.IsActive(DomainFixtures.Now.AddHours(3)));
        Assert.False(token.IsActive(DomainFixtures.Now));

        // A second revocation attempt (for example reuse detection after rotation) leaves the first record intact.
        token.Revoke(revokedAt.AddHours(1), "reuse_detected");
        Assert.Equal(revokedAt, token.RevokedAt);
        Assert.Equal("rotated", token.RevokedReason);
        Assert.Equal(replacement, token.ReplacedByTokenHash);
    }

    [Fact]
    public void Department_normalizes_values_and_toggles_active_state()
    {
        var department = Department.Create(
            "  Road Maintenance  ",
            "  rdm  ",
            "  Fixes roads and drains  ",
            "  roads@civicpulse.test  ",
            "  +94 11 222 3333  ",
            DomainFixtures.Now);

        Assert.NotEqual(Guid.Empty, department.Id);
        Assert.Equal("Road Maintenance", department.Name);
        Assert.Equal("RDM", department.Code);
        Assert.Equal("Fixes roads and drains", department.Description);
        Assert.Equal("roads@civicpulse.test", department.ContactEmail);
        Assert.Equal("+94 11 222 3333", department.ContactPhone);
        Assert.True(department.IsActive);
        Assert.Equal(DomainFixtures.Now, department.CreatedAt);
        Assert.Equal(DomainFixtures.Now, department.UpdatedAt);

        var updatedAt = DomainFixtures.Now.AddDays(1);
        department.Update("Roads and Bridges", "rdb", null, null, null, updatedAt);
        Assert.Equal("Roads and Bridges", department.Name);
        Assert.Equal("RDB", department.Code);
        Assert.Equal(string.Empty, department.Description);
        Assert.Equal(string.Empty, department.ContactEmail);
        Assert.Equal(string.Empty, department.ContactPhone);
        Assert.Equal(updatedAt, department.UpdatedAt);
        Assert.Equal(DomainFixtures.Now, department.CreatedAt);

        department.SetActive(false, updatedAt.AddHours(1));
        Assert.False(department.IsActive);
        Assert.Equal(updatedAt.AddHours(1), department.UpdatedAt);
        department.SetActive(true, updatedAt.AddHours(2));
        Assert.True(department.IsActive);

        Assert.Throws<DomainException>(() => Department.Create("A", "RD", null, null, null, DomainFixtures.Now));
        Assert.Throws<DomainException>(() => Department.Create(new string('n', 121), "RD", null, null, null, DomainFixtures.Now));
        Assert.Throws<DomainException>(() => Department.Create("Roads", "R", null, null, null, DomainFixtures.Now));
        Assert.Throws<DomainException>(() => Department.Create("Roads", "1234567890123", null, null, null, DomainFixtures.Now));
        Assert.Throws<DomainException>(() => department.Update(" ", "RD", null, null, null, DomainFixtures.Now));
    }

    [Fact]
    public void IssueCategory_normalizes_values_validates_name_and_toggles_active_state()
    {
        var category = IssueCategory.Create("  Potholes  ", "  Road surface damage  ", DomainFixtures.Now);
        Assert.NotEqual(Guid.Empty, category.Id);
        Assert.Equal("Potholes", category.Name);
        Assert.Equal("Road surface damage", category.Description);
        Assert.True(category.IsActive);
        Assert.Equal(DomainFixtures.Now, category.CreatedAt);
        Assert.Equal(DomainFixtures.Now, category.UpdatedAt);

        var updatedAt = DomainFixtures.Now.AddHours(1);
        category.Update("Road Surface", null, updatedAt);
        Assert.Equal("Road Surface", category.Name);
        Assert.Equal(string.Empty, category.Description);
        Assert.Equal(updatedAt, category.UpdatedAt);
        Assert.Equal(DomainFixtures.Now, category.CreatedAt);

        category.SetActive(false, updatedAt.AddHours(1));
        Assert.False(category.IsActive);
        category.SetActive(true, updatedAt.AddHours(2));
        Assert.True(category.IsActive);

        Assert.Throws<DomainException>(() => IssueCategory.Create("A", null, DomainFixtures.Now));
        Assert.Throws<DomainException>(() => IssueCategory.Create("   ", null, DomainFixtures.Now));
        Assert.Throws<DomainException>(() => IssueCategory.Create(new string('c', 101), null, DomainFixtures.Now));
        Assert.Equal(100, IssueCategory.Create(new string('c', 100), null, DomainFixtures.Now).Name.Length);
    }

    [Fact]
    public void SystemSetting_trims_and_validates_key_and_value_lengths()
    {
        var setting = SystemSetting.Create("Issues.MaxImagesPerIssue", " 5 ", "Maximum images per issue.", DomainFixtures.Now);
        Assert.Equal("Issues.MaxImagesPerIssue", setting.Key);
        Assert.Equal("5", setting.Value);
        Assert.Equal("Maximum images per issue.", setting.Description);
        Assert.Equal(DomainFixtures.Now, setting.UpdatedAt);

        var updatedAt = DomainFixtures.Now.AddMinutes(5);
        setting.SetValue(" 7 ", updatedAt);
        Assert.Equal("7", setting.Value);
        Assert.Equal(updatedAt, setting.UpdatedAt);

        Assert.Throws<DomainException>(() => SystemSetting.Create("", "1", "desc", DomainFixtures.Now));
        Assert.Throws<DomainException>(() => SystemSetting.Create(new string('k', 101), "1", "desc", DomainFixtures.Now));
        Assert.Throws<DomainException>(() => setting.SetValue(new string('v', 501), updatedAt));
        Assert.Equal("7", setting.Value);
        Assert.Equal(500, SystemSetting.Create("valid.key", new string('v', 500), "desc", DomainFixtures.Now).Value.Length);
    }

    [Fact]
    public void AuditLog_defaults_missing_actor_and_details_without_throwing()
    {
        var log = AuditLog.Create(null, "   ", "auth.login_failed", "User", null, null, "203.0.113.5", DomainFixtures.Now);
        Assert.NotEqual(Guid.Empty, log.Id);
        Assert.Null(log.UserId);
        Assert.Equal("system", log.UserName);
        Assert.Equal("auth.login_failed", log.Action);
        Assert.Equal("User", log.EntityType);
        Assert.Null(log.EntityId);
        Assert.Equal(string.Empty, log.Details);
        Assert.Equal("203.0.113.5", log.IpAddress);
        Assert.Equal(DomainFixtures.Now, log.CreatedAt);

        var entityId = Guid.NewGuid();
        var audit = AuditLog.Create(DomainFixtures.ManagerId, "  Maya Manager  ", "issue.status_changed", "Issue", entityId, "Submitted -> UnderReview", null, DomainFixtures.Now);
        Assert.Equal(DomainFixtures.ManagerId, audit.UserId);
        Assert.Equal("Maya Manager", audit.UserName);
        Assert.Equal(entityId, audit.EntityId);
        Assert.Equal("Submitted -> UnderReview", audit.Details);
        Assert.Null(audit.IpAddress);
    }

    [Fact]
    public void IssueImage_sanitizes_file_names_and_validates_metadata()
    {
        var issueId = Guid.NewGuid();
        var image = IssueImage.Create(issueId, "stored.png", "  ../../etc/evidence photo.png  ", "image/png", 2048, DomainFixtures.ReporterId, DomainFixtures.Now);
        Assert.NotEqual(Guid.Empty, image.Id);
        Assert.Equal(issueId, image.IssueId);
        Assert.Equal("stored.png", image.StoredFileName);
        // Directory components are stripped; the stored name is never derived from the original client path.
        Assert.Equal("evidence photo.png", image.OriginalFileName);
        Assert.Equal("image/png", image.ContentType);
        Assert.Equal(2048, image.SizeBytes);
        Assert.Equal(DomainFixtures.ReporterId, image.UploadedById);
        Assert.Equal(DomainFixtures.Now, image.CreatedAt);

        Assert.Equal("image", IssueImage.Create(issueId, "stored.png", "   ", "image/png", 1, DomainFixtures.ReporterId, DomainFixtures.Now).OriginalFileName);
        Assert.Equal("image", IssueImage.Create(issueId, "stored.png", null!, "image/png", 1, DomainFixtures.ReporterId, DomainFixtures.Now).OriginalFileName);

        var longName = new string('a', 150) + "." + new string('b', 100) + ".png";
        var truncated = IssueImage.Create(issueId, "stored.png", longName, "image/png", 1, DomainFixtures.ReporterId, DomainFixtures.Now);
        Assert.Equal(200, truncated.OriginalFileName.Length);
        Assert.Equal(longName[^200..], truncated.OriginalFileName);
        Assert.EndsWith(".png", truncated.OriginalFileName);

        Assert.Throws<DomainException>(() => IssueImage.Create(Guid.Empty, "stored.png", "photo.png", "image/png", 1, DomainFixtures.ReporterId, DomainFixtures.Now));
        Assert.Throws<DomainException>(() => IssueImage.Create(issueId, "stored.png", "photo.png", "image/png", 1, Guid.Empty, DomainFixtures.Now));
        Assert.Throws<DomainException>(() => IssueImage.Create(issueId, "  ", "photo.png", "image/png", 1, DomainFixtures.ReporterId, DomainFixtures.Now));
        Assert.Throws<DomainException>(() => IssueImage.Create(issueId, "stored.png", "photo.png", "", 1, DomainFixtures.ReporterId, DomainFixtures.Now));
        Assert.Throws<DomainException>(() => IssueImage.Create(issueId, "stored.png", "photo.png", "image/png", 0, DomainFixtures.ReporterId, DomainFixtures.Now));
        Assert.Throws<DomainException>(() => IssueImage.Create(issueId, "stored.png", "photo.png", "image/png", -5, DomainFixtures.ReporterId, DomainFixtures.Now));
    }
}
