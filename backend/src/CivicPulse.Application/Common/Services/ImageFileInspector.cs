namespace CivicPulse.Application.Common.Services;

/// <summary>
/// Validates uploaded images by declared type, size and magic bytes. The client-supplied content type is
/// never trusted on its own; files must have a real JPEG, PNG or WebP signature consistent with their extension.
/// </summary>
public static class ImageFileInspector
{
    public const int MaxAllowedBytesHardCap = 20 * 1024 * 1024;

    private static readonly IReadOnlyDictionary<string, string[]> AllowedExtensions = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        ["image/jpeg"] = [".jpg", ".jpeg"],
        ["image/png"] = [".png"],
        ["image/webp"] = [".webp"]
    };

    public static bool IsAllowedContentType(string? contentType) =>
        !string.IsNullOrWhiteSpace(contentType) && AllowedExtensions.ContainsKey(contentType);

    public static string GetExtension(string contentType) => contentType.ToLowerInvariant() switch
    {
        "image/jpeg" => ".jpg",
        "image/png" => ".png",
        "image/webp" => ".webp",
        _ => throw new ArgumentOutOfRangeException(nameof(contentType), contentType, "Unsupported image content type.")
    };

    public static bool IsExtensionConsistent(string contentType, string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return false;
        }

        // Both a base name and an extension are required, so names such as ".png" or "photo." are rejected.
        var extension = Path.GetExtension(fileName);
        var baseName = Path.GetFileNameWithoutExtension(fileName);
        return !string.IsNullOrWhiteSpace(baseName)
               && AllowedExtensions.TryGetValue(contentType, out var allowed)
               && allowed.Contains(extension, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Detects the image type from its magic bytes; returns null when the signature is not an allowed image format.</summary>
    public static string? DetectContentType(ReadOnlySpan<byte> header)
    {
        if (header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
        {
            return "image/jpeg";
        }

        ReadOnlySpan<byte> pngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        if (header.Length >= 8 && header[..8].SequenceEqual(pngSignature))
        {
            return "image/png";
        }

        if (header.Length >= 12
            && header[0] == (byte)'R' && header[1] == (byte)'I' && header[2] == (byte)'F' && header[3] == (byte)'F'
            && header[8] == (byte)'W' && header[9] == (byte)'E' && header[10] == (byte)'B' && header[11] == (byte)'P')
        {
            return "image/webp";
        }

        return null;
    }
}
