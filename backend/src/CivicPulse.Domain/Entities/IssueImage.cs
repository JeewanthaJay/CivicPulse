using CivicPulse.Domain.Exceptions;

namespace CivicPulse.Domain.Entities;

/// <summary>Evidence image attached to an issue. Files live in storage; only metadata lives in the database.</summary>
public class IssueImage
{
    public Guid Id { get; private set; }
    public Guid IssueId { get; private set; }
    public Issue? Issue { get; private set; }
    public string StoredFileName { get; private set; } = string.Empty;
    public string OriginalFileName { get; private set; } = string.Empty;
    public string ContentType { get; private set; } = string.Empty;
    public long SizeBytes { get; private set; }
    public Guid UploadedById { get; private set; }
    public ApplicationUser? UploadedBy { get; private set; }
    public DateTime CreatedAt { get; private set; }

    private IssueImage()
    {
    }

    public static IssueImage Create(
        Guid issueId,
        string storedFileName,
        string originalFileName,
        string contentType,
        long sizeBytes,
        Guid uploadedById,
        DateTime nowUtc)
    {
        if (issueId == Guid.Empty || uploadedById == Guid.Empty)
        {
            throw new DomainException("An image must belong to an issue and an uploader.");
        }

        if (string.IsNullOrWhiteSpace(storedFileName) || string.IsNullOrWhiteSpace(contentType) || sizeBytes <= 0)
        {
            throw new DomainException("Invalid image metadata.");
        }

        return new IssueImage
        {
            Id = Guid.NewGuid(),
            IssueId = issueId,
            StoredFileName = storedFileName,
            OriginalFileName = SanitizeFileName(originalFileName),
            ContentType = contentType,
            SizeBytes = sizeBytes,
            UploadedById = uploadedById,
            CreatedAt = nowUtc
        };
    }

    private static string SanitizeFileName(string? fileName)
    {
        var name = Path.GetFileName(fileName ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            return "image";
        }

        return name.Length > 200 ? name[^200..] : name;
    }
}
