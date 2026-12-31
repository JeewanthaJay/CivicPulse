using CivicPulse.Application.Common.Interfaces;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace CivicPulse.Infrastructure.Storage;

public sealed class StorageOptions
{
    public const string SectionName = "Storage";

    /// <summary>Upload directory, relative to the API content root unless absolute.</summary>
    public string UploadPath { get; set; } = "uploads";

    /// <summary>Public request path under which uploaded evidence is served.</summary>
    public string RequestPath { get; set; } = "/uploads";
}

/// <summary>
/// Stores uploads on the local filesystem beneath a single configured root. All paths are resolved and checked
/// to remain inside that root, so traversal sequences can never escape it.
/// </summary>
public sealed class LocalFileStorage : IFileStorage
{
    private readonly string _rootPath;

    public LocalFileStorage(IOptions<StorageOptions> options, IHostEnvironment environment)
    {
        var configured = options.Value.UploadPath;
        _rootPath = Path.GetFullPath(Path.IsPathRooted(configured) ? configured : Path.Combine(environment.ContentRootPath, configured));
        Directory.CreateDirectory(_rootPath);
    }

    public async Task<string> SaveAsync(string relativePath, Stream content, CancellationToken cancellationToken)
    {
        var normalized = NormalizeRelativePath(relativePath);
        var fullPath = ResolveSafePath(normalized);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await using var fileStream = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        await content.CopyToAsync(fileStream, cancellationToken);
        await fileStream.FlushAsync(cancellationToken);
        return normalized;
    }

    public Task DeleteAsync(string relativePath, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var fullPath = ResolveSafePath(NormalizeRelativePath(relativePath));
        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }

        return Task.CompletedTask;
    }

    public string RootPath => _rootPath;

    private static string NormalizeRelativePath(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            throw new ArgumentException("A relative storage path is required.", nameof(relativePath));
        }

        return relativePath.Replace('\\', '/').TrimStart('/');
    }

    private string ResolveSafePath(string normalizedRelativePath)
    {
        var fullPath = Path.GetFullPath(Path.Combine(_rootPath, normalizedRelativePath.Replace('/', Path.DirectorySeparatorChar)));
        var rootWithSeparator = _rootPath.EndsWith(Path.DirectorySeparatorChar)
            ? _rootPath
            : _rootPath + Path.DirectorySeparatorChar;

        if (!fullPath.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("The resolved storage path escapes the upload root.");
        }

        return fullPath;
    }
}
