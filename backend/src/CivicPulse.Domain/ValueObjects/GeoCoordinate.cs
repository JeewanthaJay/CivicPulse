using CivicPulse.Domain.Exceptions;

namespace CivicPulse.Domain.ValueObjects;

/// <summary>
/// A validated WGS84 coordinate. Used by map, distance and duplicate-detection logic.
/// </summary>
public readonly record struct GeoCoordinate
{
    public double Latitude { get; }
    public double Longitude { get; }

    public GeoCoordinate(double latitude, double longitude)
    {
        if (double.IsNaN(latitude) || double.IsInfinity(latitude) || latitude is < -90 or > 90)
        {
            throw new DomainException("Latitude must be between -90 and 90 degrees.");
        }

        if (double.IsNaN(longitude) || double.IsInfinity(longitude) || longitude is < -180 or > 180)
        {
            throw new DomainException("Longitude must be between -180 and 180 degrees.");
        }

        Latitude = latitude;
        Longitude = longitude;
    }

    /// <summary>Rounds the coordinate to the given number of decimal places (used for privacy on public maps).</summary>
    public GeoCoordinate Round(int decimals)
    {
        var digits = Math.Clamp(decimals, 0, 7);
        return new GeoCoordinate(Math.Round(Latitude, digits), Math.Round(Longitude, digits));
    }

    public override string ToString() => $"{Latitude:F6},{Longitude:F6}";
}
