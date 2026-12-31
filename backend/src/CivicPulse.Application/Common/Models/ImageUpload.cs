namespace CivicPulse.Application.Common.Models;

/// <summary>Framework-agnostic description of an uploaded file handed from the API to the application layer.</summary>
public sealed record ImageUpload(string FileName, string ContentType, long Length, Stream Content);
