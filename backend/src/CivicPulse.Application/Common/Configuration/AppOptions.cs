namespace CivicPulse.Application.Common.Configuration;

/// <summary>General application options bound from the "App" configuration section.</summary>
public sealed class AppOptions
{
    public const string SectionName = "App";

    /// <summary>Public URL of the React client, used to build links in emails (e.g. password reset).</summary>
    public string ClientUrl { get; set; } = "http://localhost:5173";
}
