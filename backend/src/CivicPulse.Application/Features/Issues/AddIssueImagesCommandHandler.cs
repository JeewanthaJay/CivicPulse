using CivicPulse.Application.Common.Exceptions;
using CivicPulse.Application.Common.Interfaces;
using CivicPulse.Application.Common.Mapping;
using CivicPulse.Application.Common.Messaging;
using CivicPulse.Application.Common.Models;
using CivicPulse.Application.Common.Security;
using CivicPulse.Application.Common.Services;
using CivicPulse.Application.Dtos;
using CivicPulse.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CivicPulse.Application.Features.Issues;

public sealed record AddIssueImagesCommand(Guid IssueId, IReadOnlyList<ImageUpload> Files) : ICommand<IssueDetailDto>;

/// <summary>
/// Validates and stores issue images. Files are checked against size limits, allowed types, extension
/// consistency and real magic bytes; stored file names are server-generated GUIDs so user input never
/// reaches the filesystem path.
/// </summary>
public sealed class AddIssueImagesCommandHandler(
    IAppDbContext db,
    IssueViewerProvider viewerProvider,
    IFileStorage fileStorage,
    AuditService audit,
    ISettingsService settings,
    TimeProvider clock) : IRequestHandler<AddIssueImagesCommand, IssueDetailDto>
{
    public async Task<IssueDetailDto> Handle(AddIssueImagesCommand request, CancellationToken cancellationToken)
    {
        var viewer = await viewerProvider.GetAsync(cancellationToken);
        var issue = await db.Issues
            .WithDetails()
            .FirstOrDefaultAsync(candidate => candidate.Id == request.IssueId, cancellationToken)
            ?? throw new NotFoundException("Issue", request.IssueId);

        if (!IssueAccessPolicy.CanView(issue, viewer))
        {
            throw new ForbiddenException("You do not have permission to access this issue.");
        }

        if (!IssueAccessPolicy.CanUploadImages(issue, viewer))
        {
            throw new ForbiddenException("You cannot attach images to this issue in its current state.");
        }

        if (request.Files.Count == 0)
        {
            throw new BadRequestException("Select at least one image to upload.");
        }

        var policy = await settings.GetIssuePolicySettingsAsync(cancellationToken);
        var maxBytes = Math.Min((long)policy.MaxImageSizeMb * 1024 * 1024, ImageFileInspector.MaxAllowedBytesHardCap);

        if (issue.Images.Count + request.Files.Count > policy.MaxImagesPerIssue)
        {
            throw new BadRequestException(
                $"An issue can have at most {policy.MaxImagesPerIssue} images. This issue already has {issue.Images.Count}.");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var storedPaths = new List<string>();

        try
        {
            foreach (var file in request.Files)
            {
                var (fileName, contentType, buffer) = await ValidateAndBufferAsync(file, maxBytes, policy.MaxImageSizeMb, cancellationToken);
                await using (buffer)
                {
                    var extension = ImageFileInspector.GetExtension(contentType);
                    var relativePath = $"issues/{issue.Id:N}/{Guid.NewGuid():N}{extension}";
                    var storedPath = await fileStorage.SaveAsync(relativePath, buffer, cancellationToken);
                    storedPaths.Add(storedPath);

                    var image = IssueImage.Create(issue.Id, storedPath, fileName, contentType, buffer.Length, viewer.UserId, now);
                    issue.AddImage(image);
                    db.IssueImages.Add(image);
                }
            }

            audit.Log("issue.images_uploaded", "Issue", issue.Id, $"{request.Files.Count} image(s) attached to {issue.ReferenceNumber}.");
            await db.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            // Never leave orphaned files behind when validation or persistence fails.
            foreach (var storedPath in storedPaths)
            {
                try
                {
                    await fileStorage.DeleteAsync(storedPath, CancellationToken.None);
                }
                catch (Exception cleanupException)
                {
                    _ = cleanupException; // best-effort cleanup; the original failure is rethrown below
                }
            }

            throw;
        }

        return issue.ToDetailDto(viewer, now, policy.ReopenWindowDays);
    }

    private static async Task<(string FileName, string ContentType, MemoryStream Buffer)> ValidateAndBufferAsync(
        ImageUpload file,
        long maxBytes,
        int maxMegabytes,
        CancellationToken cancellationToken)
    {
        var fileName = Path.GetFileName(file.FileName ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(fileName))
        {
            throw new BadRequestException("Each uploaded file must have a file name.");
        }

        if (file.Length <= 0)
        {
            throw new BadRequestException($"'{fileName}' is empty.");
        }

        if (file.Length > maxBytes)
        {
            throw new BadRequestException($"'{fileName}' exceeds the {maxMegabytes} MB size limit.");
        }

        var contentType = file.ContentType?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!ImageFileInspector.IsAllowedContentType(contentType))
        {
            throw new BadRequestException($"'{fileName}' has an unsupported file type. Only JPEG, PNG and WebP images are allowed.");
        }

        if (!ImageFileInspector.IsExtensionConsistent(contentType, fileName))
        {
            throw new BadRequestException($"'{fileName}' does not match its declared type ({contentType}).");
        }

        var buffer = new MemoryStream(capacity: (int)Math.Min(file.Length, int.MaxValue));
        try
        {
            await file.Content.CopyToAsync(buffer, cancellationToken);
            if (buffer.Length > maxBytes)
            {
                throw new BadRequestException($"'{fileName}' exceeds the {maxMegabytes} MB size limit.");
            }

            buffer.Position = 0;
            var header = new byte[12];
            var read = await buffer.ReadAsync(header.AsMemory(0, 12), cancellationToken);
            buffer.Position = 0;

            var detected = ImageFileInspector.DetectContentType(header.AsSpan(0, read));
            if (detected is null)
            {
                throw new BadRequestException($"'{fileName}' is not a valid JPEG, PNG or WebP image.");
            }

            if (!string.Equals(detected, contentType, StringComparison.OrdinalIgnoreCase))
            {
                throw new BadRequestException($"'{fileName}' content does not match its declared type ({contentType}).");
            }

            return (fileName, contentType, buffer);
        }
        catch
        {
            await buffer.DisposeAsync();
            throw;
        }
    }
}
