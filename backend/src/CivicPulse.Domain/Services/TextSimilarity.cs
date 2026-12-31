using System.Text;
using System.Text.RegularExpressions;

namespace CivicPulse.Domain.Services;

/// <summary>
/// Deterministic, dependency-free text similarity used by duplicate detection.
/// Combines token overlap (Jaccard over normalised words, including character trigrams to tolerate
/// spelling variants such as "pothole"/"potholes") with normalised Levenshtein distance.
/// </summary>
public static partial class TextSimilarity
{
    private const double TokenWeight = 0.6;
    private const double EditWeight = 0.4;

    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        "the", "a", "an", "and", "or", "of", "to", "in", "on", "at", "is", "are", "was", "were",
        "be", "been", "it", "this", "that", "there", "here", "for", "with", "has", "have", "had",
        "we", "i", "my", "our", "near", "please", "kindly", "very", "some"
    };

    /// <summary>
    /// Returns a similarity score between 0 (unrelated) and 1 (identical) for two texts.
    /// </summary>
    public static double Score(string? first, string? second)
    {
        var a = Normalize(first);
        var b = Normalize(second);

        if (a.Length == 0 || b.Length == 0)
        {
            return 0d;
        }

        if (string.Equals(a, b, StringComparison.Ordinal))
        {
            return 1d;
        }

        var tokenSimilarity = TokenJaccard(a, b);
        var editSimilarity = 1d - (double)LevenshteinDistance(a, b) / Math.Max(a.Length, b.Length);
        return Math.Clamp(TokenWeight * tokenSimilarity + EditWeight * editSimilarity, 0d, 1d);
    }

    /// <summary>Combines title and description similarity; the title is weighted slightly higher.</summary>
    public static double ScoreIssue(string? titleA, string? descriptionA, string? titleB, string? descriptionB)
    {
        var title = Score(titleA, titleB);
        var description = Score(descriptionA, descriptionB);
        return 0.55 * title + 0.45 * description;
    }

    public static string Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        var lower = input.ToLowerInvariant().Normalize(NormalizationForm.FormKC);
        var builder = new StringBuilder(lower.Length);
        foreach (var ch in lower)
        {
            if (char.IsLetterOrDigit(ch))
            {
                builder.Append(ch);
            }
            else
            {
                builder.Append(' ');
            }
        }

        return WhitespaceRegex().Replace(builder.ToString(), " ").Trim();
    }

    private static double TokenJaccard(string normalizedA, string normalizedB)
    {
        var tokensA = BuildTokens(normalizedA);
        var tokensB = BuildTokens(normalizedB);

        if (tokensA.Count == 0 || tokensB.Count == 0)
        {
            return 0d;
        }

        var intersection = tokensA.Count(tokensB.Contains);
        var union = tokensA.Count + tokensB.Count - intersection;
        return union == 0 ? 0d : (double)intersection / union;
    }

    private static HashSet<string> BuildTokens(string normalized)
    {
        var tokens = new HashSet<string>(StringComparer.Ordinal);
        var words = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        foreach (var word in words)
        {
            if (StopWords.Contains(word))
            {
                continue;
            }

            // Add the word and, for words of length >= 4, padded character trigrams so that
            // morphological variants ("pothole", "potholes") still overlap.
            tokens.Add(word);
            if (word.Length >= 4)
            {
                var padded = $"^{word}$";
                for (var i = 0; i + 3 <= padded.Length; i++)
                {
                    tokens.Add(padded.Substring(i, 3));
                }
            }
        }

        return tokens;
    }

    private static int LevenshteinDistance(string a, string b)
    {
        // Two-row dynamic programming implementation; O(min(n,m)) memory.
        if (a.Length < b.Length)
        {
            (a, b) = (b, a);
        }

        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];

        for (var j = 0; j <= b.Length; j++)
        {
            previous[j] = j;
        }

        for (var i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                current[j] = Math.Min(
                    Math.Min(current[j - 1] + 1, previous[j] + 1),
                    previous[j - 1] + cost);
            }

            (previous, current) = (current, previous);
        }

        return previous[b.Length];
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
