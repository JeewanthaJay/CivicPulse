using CivicPulse.Domain.ValueObjects;

namespace CivicPulse.Domain.Services;

/// <summary>
/// Pure geodesic helpers (great-circle distance). Kept provider- and framework-agnostic for unit testing.
/// </summary>
public static class GeoMath
{
    private const double EarthRadiusMeters = 6_371_000d;

    /// <summary>Haversine distance in meters between two coordinates.</summary>
    public static double DistanceMeters(GeoCoordinate a, GeoCoordinate b)
    {
        var lat1 = DegreesToRadians(a.Latitude);
        var lat2 = DegreesToRadians(b.Latitude);
        var deltaLat = DegreesToRadians(b.Latitude - a.Latitude);
        var deltaLon = DegreesToRadians(b.Longitude - a.Longitude);

        var h = Math.Sin(deltaLat / 2) * Math.Sin(deltaLat / 2)
                + Math.Cos(lat1) * Math.Cos(lat2) * Math.Sin(deltaLon / 2) * Math.Sin(deltaLon / 2);

        var c = 2 * Math.Atan2(Math.Sqrt(h), Math.Sqrt(1 - h));
        return EarthRadiusMeters * c;
    }

    /// <summary>
    /// Computes a latitude/longitude bounding box around a point for cheap database pre-filtering.
    /// The exact distance is always verified afterwards with <see cref="DistanceMeters"/>.
    /// When the box crosses the antimeridian (±180° longitude) the returned
    /// <paramref name="MinLon"/> is greater than <paramref name="MaxLon"/> and the longitude range wraps around the globe.
    /// A range spanning 180° or more in each direction from the centre is returned as the full [-180, 180] interval.
    /// </summary>
    public static (double MinLat, double MaxLat, double MinLon, double MaxLon) BoundingBox(GeoCoordinate center, double radiusMeters)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(radiusMeters);

        var latDelta = radiusMeters / EarthRadiusMeters * 180d / Math.PI;
        var cosLat = Math.Cos(DegreesToRadians(center.Latitude));
        // Guard against division by zero near the poles; any longitude at the pole is the same point.
        var lonDelta = cosLat < 1e-6 ? 180d : latDelta / cosLat;

        var minLat = Math.Max(-90d, center.Latitude - latDelta);
        var maxLat = Math.Min(90d, center.Latitude + latDelta);

        if (lonDelta >= 180d)
        {
            return (minLat, maxLat, -180d, 180d);
        }

        var rawMinLon = center.Longitude - lonDelta;
        var rawMaxLon = center.Longitude + lonDelta;
        if (rawMaxLon > 180d)
        {
            // Wraps east across the antimeridian: e.g. 179.9° ± 0.3° -> [179.6°, -179.8°].
            return (minLat, maxLat, rawMinLon, rawMaxLon - 360d);
        }

        if (rawMinLon < -180d)
        {
            // Wraps west across the antimeridian: e.g. -179.9° ± 0.3° -> [179.8°, -179.6°].
            return (minLat, maxLat, rawMinLon + 360d, rawMaxLon);
        }

        return (minLat, maxLat, rawMinLon, rawMaxLon);
    }

    private static double DegreesToRadians(double degrees) => degrees * Math.PI / 180d;
}
