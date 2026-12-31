namespace CivicPulse.Domain.Constants;

/// <summary>
/// Keys and safe defaults for runtime-editable system settings (stored in the SystemSettings table).
/// </summary>
public static class SystemSettingKeys
{
    public const string DuplicateMaxDistanceMeters = "DuplicateDetection.MaxDistanceMeters";
    public const string DuplicateMinTextSimilarity = "DuplicateDetection.MinTextSimilarity";
    public const string DuplicateCandidateWindowDays = "DuplicateDetection.CandidateWindowDays";
    public const string DuplicateMaxCandidates = "DuplicateDetection.MaxCandidates";
    public const string MaxImagesPerIssue = "Issues.MaxImagesPerIssue";
    public const string MaxImageSizeMb = "Issues.MaxImageSizeMb";
    public const string ReopenWindowDays = "Issues.ReopenWindowDays";

    public const int DefaultDuplicateMaxDistanceMeters = 150;
    public const double DefaultDuplicateMinTextSimilarity = 0.45;
    public const int DefaultDuplicateCandidateWindowDays = 90;
    public const int DefaultDuplicateMaxCandidates = 5;
    public const int DefaultMaxImagesPerIssue = 5;
    public const int DefaultMaxImageSizeMb = 5;
    public const int DefaultReopenWindowDays = 14;

    public sealed record SettingDefinition(string Key, string DefaultValue, string Description, string ValueType);

    public static readonly IReadOnlyList<SettingDefinition> Definitions =
    [
        new(DuplicateMaxDistanceMeters, DefaultDuplicateMaxDistanceMeters.ToString(), "Maximum distance (metres) between two reports to be considered possible duplicates.", "int"),
        new(DuplicateMinTextSimilarity, DefaultDuplicateMinTextSimilarity.ToString(System.Globalization.CultureInfo.InvariantCulture), "Minimum combined title/description similarity (0.0 - 1.0) for a duplicate candidate.", "double"),
        new(DuplicateCandidateWindowDays, DefaultDuplicateCandidateWindowDays.ToString(), "Only active issues created within this many days are checked as duplicate candidates.", "int"),
        new(DuplicateMaxCandidates, DefaultDuplicateMaxCandidates.ToString(), "Maximum number of possible duplicates returned for a report.", "int"),
        new(MaxImagesPerIssue, DefaultMaxImagesPerIssue.ToString(), "Maximum number of images attached to a single issue.", "int"),
        new(MaxImageSizeMb, DefaultMaxImageSizeMb.ToString(), "Maximum size of a single uploaded image in megabytes.", "int"),
        new(ReopenWindowDays, DefaultReopenWindowDays.ToString(), "Number of days after resolution during which a citizen may reopen their issue.", "int")
    ];
}
