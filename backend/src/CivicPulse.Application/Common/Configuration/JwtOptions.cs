namespace CivicPulse.Application.Common.Configuration;

/// <summary>JWT configuration bound from the "Jwt" configuration section (values come from env vars / user secrets).</summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "CivicPulse";

    public string Audience { get; set; } = "CivicPulse.Client";

    /// <summary>HMAC-SHA256 signing key. Must be at least 32 characters; never committed to source control.</summary>
    public string SigningKey { get; set; } = string.Empty;

    public int AccessTokenMinutes { get; set; } = 15;

    public int RefreshTokenDays { get; set; } = 7;

    /// <summary>Name of the HttpOnly cookie that carries the refresh token for browser clients.</summary>
    public string RefreshTokenCookieName { get; set; } = "civicpulse_rt";
}
