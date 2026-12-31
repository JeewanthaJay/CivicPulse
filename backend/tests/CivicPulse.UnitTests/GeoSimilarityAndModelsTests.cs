using CivicPulse.Application.Common.Models;
using CivicPulse.Application.Common.Services;
using CivicPulse.Domain.Exceptions;
using CivicPulse.Domain.Services;
using CivicPulse.Domain.ValueObjects;

namespace CivicPulse.UnitTests;

public sealed class GeoSimilarityAndModelsTests
{
    // ---------------------------------------------------------------------
    // GeoCoordinate
    // ---------------------------------------------------------------------

    [Fact]
    public void GeoCoordinate_accepts_valid_wgs84_bounds_and_exposes_components()
    {
        var coordinate = new GeoCoordinate(6.9271, 79.8612);
        Assert.Equal(6.9271, coordinate.Latitude);
        Assert.Equal(79.8612, coordinate.Longitude);
        Assert.Equal(new GeoCoordinate(6.9271, 79.8612), coordinate);
        Assert.Equal("6.927100,79.861200", coordinate.ToString());

        // Extreme but valid coordinates are allowed.
        Assert.Equal(-90, new GeoCoordinate(-90, -180).Latitude);
        Assert.Equal(90, new GeoCoordinate(90, 180).Latitude);
        Assert.Equal(0, new GeoCoordinate(0, 0).Latitude);
    }

    [Theory]
    [InlineData(90.0001, 0)]
    [InlineData(-90.0001, 0)]
    [InlineData(double.NaN, 0)]
    [InlineData(double.PositiveInfinity, 0)]
    [InlineData(double.NegativeInfinity, 0)]
    [InlineData(0, 180.0001)]
    [InlineData(0, -180.0001)]
    [InlineData(0, double.NaN)]
    [InlineData(0, double.PositiveInfinity)]
    [InlineData(0, double.NegativeInfinity)]
    public void GeoCoordinate_rejects_out_of_range_and_non_finite_values(double latitude, double longitude)
    {
        var exception = Assert.Throws<DomainException>(() => new GeoCoordinate(latitude, longitude));
        Assert.Contains(latitude is < -90 or > 90 || double.IsNaN(latitude) || double.IsInfinity(latitude) ? "Latitude" : "Longitude", exception.Message);
    }

    [Fact]
    public void GeoCoordinate_round_truncates_precision_and_clamps_the_decimal_count()
    {
        var coordinate = new GeoCoordinate(6.92714, 79.86126);

        var threeDecimals = coordinate.Round(3);
        Assert.Equal(6.927, threeDecimals.Latitude);
        Assert.Equal(79.861, threeDecimals.Longitude);
        // Projects into a valid coordinate and is not the exact original.
        Assert.NotEqual(coordinate.Latitude, threeDecimals.Latitude);

        var twoDecimals = coordinate.Round(2);
        Assert.Equal(6.93, twoDecimals.Latitude);
        Assert.Equal(79.86, twoDecimals.Longitude);

        // Negative decimal counts clamp to whole numbers; enormous counts clamp to 7 decimals.
        var whole = coordinate.Round(-5);
        Assert.Equal(Math.Round(coordinate.Latitude, 0), whole.Latitude);
        Assert.Equal(Math.Round(coordinate.Longitude, 0), whole.Longitude);
        var precise = new GeoCoordinate(6.123456789, 79.987654321).Round(99);
        Assert.Equal(6.1234568, precise.Latitude);
        Assert.Equal(79.9876543, precise.Longitude);
        // Rounding never violates latitude bounds, even at the poles.
        var pole = new GeoCoordinate(89.99999, 179.99999).Round(0);
        Assert.Equal(90, pole.Latitude);
        Assert.Equal(180, pole.Longitude);
    }

    // ---------------------------------------------------------------------
    // GeoMath
    // ---------------------------------------------------------------------

    [Fact]
    public void GeoMath_distance_is_zero_for_identical_points_and_symmetric()
    {
        var colombo = new GeoCoordinate(6.9271, 79.8612);
        var kandy = new GeoCoordinate(7.2906, 80.6337);

        Assert.Equal(0, GeoMath.DistanceMeters(colombo, colombo));
        Assert.Equal(0, GeoMath.DistanceMeters(colombo, new GeoCoordinate(6.9271, 79.8612)));
        Assert.Equal(GeoMath.DistanceMeters(colombo, kandy), GeoMath.DistanceMeters(kandy, colombo), 9);
        Assert.True(GeoMath.DistanceMeters(colombo, kandy) > 90_000);
    }

    [Fact]
    public void GeoMath_distance_matches_known_great_circle_reference_values()
    {
        const double metersPerDegreeAtEquator = 111_194.93;

        // One degree of latitude is ~111.195 km anywhere on the sphere.
        var oneDegreeLatitude = GeoMath.DistanceMeters(new GeoCoordinate(0, 0), new GeoCoordinate(1, 0));
        Assert.InRange(oneDegreeLatitude, 111_000, 111_400);

        // One degree of longitude shrinks with the cosine of latitude.
        var atEquator = GeoMath.DistanceMeters(new GeoCoordinate(0, 0), new GeoCoordinate(0, 1));
        var atSixty = GeoMath.DistanceMeters(new GeoCoordinate(60, 0), new GeoCoordinate(60, 1));
        Assert.InRange(atEquator, 111_000, 111_400);
        Assert.InRange(atSixty, atEquator * 0.49, atEquator * 0.51);
        Assert.InRange(atEquator / metersPerDegreeAtEquator, 0.999, 1.001);

        // A 0.0009 degree latitude step is roughly 100 metres (used for the duplicate-detection radius).
        var hundredMetres = GeoMath.DistanceMeters(new GeoCoordinate(6.9271, 79.8612), new GeoCoordinate(6.9280, 79.8612));
        Assert.InRange(hundredMetres, 95, 105);

        // Antipodal points are half the Earth's circumference (~20,015 km with R = 6,371,000 m).
        var antipodal = GeoMath.DistanceMeters(new GeoCoordinate(0, 0), new GeoCoordinate(0, 180));
        Assert.InRange(antipodal, 20_000_000, 20_020_000);
    }

    [Fact]
    public void GeoMath_bounding_box_contains_the_centre_and_nearby_points_and_excludes_distant_ones()
    {
        var centre = new GeoCoordinate(6.9271, 79.8612);
        var (minLat, maxLat, minLon, maxLon) = GeoMath.BoundingBox(centre, 150);

        Assert.True(minLat < centre.Latitude && maxLat > centre.Latitude);
        Assert.True(minLon < centre.Longitude && maxLon > centre.Longitude);
        // 150 m is ~0.00135 degrees of latitude; longitude is slightly wider in degrees at 6.9 degrees north.
        Assert.InRange(maxLat - centre.Latitude, 0.00130, 0.00140);
        Assert.InRange(maxLon - centre.Longitude, 0.00130, 0.00145);
        Assert.True(maxLon - centre.Longitude > maxLat - centre.Latitude);

        // Points genuinely within 150 m fall inside the pre-filter box.
        foreach (var (dlat, dlon) in new[] { (0.0010, 0.0), (-0.0010, 0.0), (0.0, 0.0010), (0.0, -0.0010), (0.0007, 0.0007), (-0.0007, -0.0007) })
        {
            var candidate = new GeoCoordinate(centre.Latitude + dlat, centre.Longitude + dlon);
            Assert.True(GeoMath.DistanceMeters(centre, candidate) <= 150, "Test point should be inside 150 m.");
            Assert.InRange(candidate.Latitude, minLat, maxLat);
            Assert.InRange(candidate.Longitude, minLon, maxLon);
        }

        // Points far outside the radius fall outside at least one edge of the box.
        var north = new GeoCoordinate(centre.Latitude + 0.0020, centre.Longitude);
        var east = new GeoCoordinate(centre.Latitude, centre.Longitude + 0.0020);
        Assert.True(north.Latitude > maxLat);
        Assert.True(east.Longitude > maxLon);
        Assert.True(GeoMath.DistanceMeters(centre, north) > 200);
        Assert.True(GeoMath.DistanceMeters(centre, east) > 200);
    }

    [Fact]
    public void GeoMath_bounding_box_handles_zero_radius_and_polar_clamping()
    {
        var centre = new GeoCoordinate(6.9271, 79.8612);
        var zero = GeoMath.BoundingBox(centre, 0);
        Assert.Equal(centre.Latitude, zero.MinLat);
        Assert.Equal(centre.Latitude, zero.MaxLat);
        Assert.Equal(centre.Longitude, zero.MinLon);
        Assert.Equal(centre.Longitude, zero.MaxLon);

        // At the pole the cosine guard makes the longitude span the whole world, and latitude never exceeds 90.
        var pole = new GeoCoordinate(90, 10);
        var box = GeoMath.BoundingBox(pole, 10_000);
        Assert.True(box.MaxLat <= 90);
        Assert.Equal(90, box.MaxLat);
        Assert.Equal(-180, box.MinLon);
        Assert.Equal(180, box.MaxLon);

        // A huge radius still produces a valid, clamped box near the poles.
        var wide = GeoMath.BoundingBox(pole, 50_000_000);
        Assert.Equal(-90, wide.MinLat);
        Assert.Equal(90, wide.MaxLat);
        Assert.Equal(-180, wide.MinLon);
        Assert.Equal(180, wide.MaxLon);

        // Any radius large enough for the longitude span to reach 180° covers every meridian.
        var nearPole = GeoMath.BoundingBox(new GeoCoordinate(89.5, 10), 200_000);
        var nearPoleExpected = 200_000 / 6_371_000d * 180d / Math.PI / Math.Cos(89.5 * Math.PI / 180d);
        Assert.True(nearPoleExpected >= 180, "Test radius should cover every meridian at this latitude.");
        Assert.Equal(-180, nearPole.MinLon);
        Assert.Equal(180, nearPole.MaxLon);
        Assert.True(nearPole.MinLat < 89.5 && nearPole.MaxLat <= 90);

        // Negative radii are a programming error.
        Assert.Throws<ArgumentOutOfRangeException>(() => GeoMath.BoundingBox(centre, -1));
    }

    [Fact]
    public void GeoMath_bounding_box_wraps_across_the_antimeridian()
    {
        // East of the dateline: 179.9° ± ~0.3° -> [179.7°, -179.8°] with MinLon > MaxLon signalling the wrap.
        var east = GeoMath.BoundingBox(new GeoCoordinate(0, 179.9), 33_000);
        Assert.True(east.MinLon > east.MaxLon);
        Assert.InRange(east.MinLon, 179.6, 179.7);
        Assert.InRange(east.MaxLon, -179.9, -179.8);
        // A point just across the line (179.95° E) is inside the wrapped range; so is one just west of the line (-179.95°).
        Assert.True(179.95 >= east.MinLon || 179.95 <= east.MaxLon);
        Assert.True(-179.95 >= east.MinLon || -179.95 <= east.MaxLon);
        // A point on the opposite side of the globe is outside the wrapped range.
        Assert.False(0 >= east.MinLon || 0 <= east.MaxLon);

        // West of the dateline: -179.9° ± ~0.3° -> [179.8°, -179.6°].
        var west = GeoMath.BoundingBox(new GeoCoordinate(0, -179.9), 33_000);
        Assert.True(west.MinLon > west.MaxLon);
        Assert.InRange(west.MinLon, 179.8, 179.9);
        Assert.InRange(west.MaxLon, -179.7, -179.6);
        Assert.True(-179.95 >= west.MinLon || -179.95 <= west.MaxLon);
        Assert.True(179.95 >= west.MinLon || 179.95 <= west.MaxLon);

        // Ordinary boxes far from the dateline never signal a wrap.
        var interior = GeoMath.BoundingBox(new GeoCoordinate(6.9271, 79.8612), 150);
        Assert.True(interior.MinLon <= interior.MaxLon);
    }

    // ---------------------------------------------------------------------
    // TextSimilarity
    // ---------------------------------------------------------------------

    [Fact]
    public void TextSimilarity_normalizes_case_punctuation_width_and_whitespace()
    {
        Assert.Equal("deep pothole on galle road", TextSimilarity.Normalize("  Deep   Pothole, on GALLE road!!  "));
        // Full-width characters are folded to their ASCII equivalents.
        Assert.Equal("pothole 42", TextSimilarity.Normalize("ＰＯＴＨＯＬＥ　４２"));
        // Letters outside ASCII are lower-cased and kept as letters (accents are not stripped).
        Assert.Equal("héllo world 42", TextSimilarity.Normalize("Héllo,\tWORLD\n42"));
        Assert.Equal(string.Empty, TextSimilarity.Normalize(null));
        Assert.Equal(string.Empty, TextSimilarity.Normalize("   "));
        Assert.Equal(string.Empty, TextSimilarity.Normalize("!!! --- ..."));
    }

    [Fact]
    public void TextSimilarity_returns_one_for_equivalent_text_and_zero_for_empty_input()
    {
        Assert.Equal(1d, TextSimilarity.Score("Deep pothole on Galle Road!", "  deep   POTHOLE on galle road "));
        Assert.Equal(1d, TextSimilarity.Score("ＰＯＴＨＯＬＥ", "pothole"));
        Assert.Equal(0d, TextSimilarity.Score(null, "pothole"));
        Assert.Equal(0d, TextSimilarity.Score("pothole", ""));
        Assert.Equal(0d, TextSimilarity.Score("   ", "   "));
        Assert.Equal(0d, TextSimilarity.Score("!!!", "pothole"));
        Assert.Equal(0d, TextSimilarity.Score(null, null));
    }

    [Fact]
    public void TextSimilarity_tolerates_spelling_variants_stop_words_and_ranks_related_text_higher()
    {
        var original = "Deep pothole on Galle Road near the public library";
        var pluralVariant = "Deep potholes on Galle Road near the public library";
        var stopWordVariant = "A deep pothole on Galle Road near public library";
        var unrelated = "Overgrown tree branches are blocking the pedestrian crossing completely";

        var pluralScore = TextSimilarity.Score(original, pluralVariant);
        var stopWordScore = TextSimilarity.Score(original, stopWordVariant);
        var unrelatedScore = TextSimilarity.Score(original, unrelated);

        // Singular/plural variants share tokens and character trigrams.
        Assert.InRange(pluralScore, 0.8, 1.0);
        Assert.True(pluralScore < 1.0);
        // Filler words carry almost no weight.
        Assert.True(stopWordScore > 0.85, $"Expected stop-word variant to score highly but got {stopWordScore}.");
        Assert.True(stopWordScore < 1.0);
        // Unrelated text scores far below the configured default threshold of 0.45.
        Assert.InRange(unrelatedScore, 0.0, 0.35);
        Assert.InRange(pluralScore, 0.85, 0.98);
        // Both variants stay comfortably above the default 0.45 duplicate threshold and far above unrelated text.
        Assert.True(pluralScore > 0.45);
        Assert.True(stopWordScore > pluralScore);
        Assert.True(pluralScore > unrelatedScore + 0.4);
    }

    [Fact]
    public void TextSimilarity_is_symmetric_bounded_and_monotonic_with_more_shared_words()
    {
        const string a = "Large pothole causing traffic near the school gate";
        const string b = "Large pothole causing delays near the school gate";
        const string c = "Large pothole near the school gate";
        const string d = "Broken street light on the opposite side of town";

        Assert.Equal(TextSimilarity.Score(a, b), TextSimilarity.Score(b, a));
        Assert.Equal(TextSimilarity.ScoreIssue("Pothole", "Large hole", "Pothole", "Large hole"), TextSimilarity.ScoreIssue("Large hole", "Pothole", "Large hole", "Pothole"), 12);

        foreach (var (first, second) in new[] { (a, b), (a, c), (a, d), (b, c), (b, d), (c, d) })
        {
            var score = TextSimilarity.Score(first, second);
            Assert.InRange(score, 0d, 1d);
            Assert.Equal(score, TextSimilarity.Score(second, first));
        }

        // A text is always most similar to itself, and a near-duplicate beats a differently worded report.
        Assert.Equal(1d, TextSimilarity.Score(a, a));
        Assert.True(TextSimilarity.Score(a, b) > TextSimilarity.Score(a, c));
        Assert.True(TextSimilarity.Score(a, c) > TextSimilarity.Score(a, d));
        // One differing word ("traffic" vs "delays") still yields a strong score well above the default 0.45 threshold.
        Assert.InRange(TextSimilarity.Score(a, b), 0.70, 0.80);
        // Replacing the key noun with an unrelated word scores much lower.
        Assert.True(TextSimilarity.Score(a, d) < 0.45);
        Assert.True(TextSimilarity.Score(a, c) > 0.45);
    }

    [Fact]
    public void TextSimilarity_issue_score_weights_title_more_heavily_than_description()
    {
        const string title = "Deep pothole on Galle Road";
        const string unrelatedTitle = "Overgrown tree branches over the footpath";
        const string description = "A large pothole has opened and vehicles are swerving to avoid it every morning.";
        const string unrelatedDescription = "Branches hang so low that pedestrians have to step onto the busy road to pass.";

        Assert.Equal(1d, TextSimilarity.ScoreIssue(title, description, title, description));

        // Same title + completely different description = 0.55; completely different title + same description = 0.45.
        Assert.Equal(0.55d, TextSimilarity.ScoreIssue(title, "x", title, "y"), 12);
        Assert.Equal(0.45d, TextSimilarity.ScoreIssue("x", description, "y", description), 12);

        var similar = TextSimilarity.ScoreIssue(title, description, "Deep pothole on Galle Road", description);
        var different = TextSimilarity.ScoreIssue(title, description, unrelatedTitle, unrelatedDescription);
        Assert.Equal(1d, similar, 12);
        Assert.InRange(different, 0d, 0.35);
        Assert.True(similar > different);
    }

    // ---------------------------------------------------------------------
    // ImageFileInspector
    // ---------------------------------------------------------------------

    [Fact]
    public void ImageFileInspector_detects_only_genuine_jpeg_png_and_webp_signatures()
    {
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46];
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D];
        byte[] webp = [0x52, 0x49, 0x46, 0x46, 0x24, 0x00, 0x00, 0x00, 0x57, 0x45, 0x42, 0x50, 0x56, 0x50, 0x38];

        Assert.Equal("image/jpeg", ImageFileInspector.DetectContentType(jpeg));
        Assert.Equal("image/png", ImageFileInspector.DetectContentType(png));
        Assert.Equal("image/webp", ImageFileInspector.DetectContentType(webp));
        // The JPEG signature is three bytes; a three-byte buffer is sufficient.
        Assert.Equal("image/jpeg", ImageFileInspector.DetectContentType([0xFF, 0xD8, 0xFF]));

        // Truncated or forged signatures are rejected.
        Assert.Null(ImageFileInspector.DetectContentType([0xFF, 0xD8]));
        Assert.Null(ImageFileInspector.DetectContentType([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A]));
        Assert.Null(ImageFileInspector.DetectContentType([0x52, 0x49, 0x46, 0x46, 0x24, 0x00, 0x00, 0x00, 0x57, 0x45, 0x42, 0x41]));
        Assert.Null(ImageFileInspector.DetectContentType("this is not an image"u8));
        Assert.Null(ImageFileInspector.DetectContentType("GIF89a"u8));
        Assert.Null(ImageFileInspector.DetectContentType("BM"u8));
        Assert.Null(ImageFileInspector.DetectContentType([]));
        // A PNG signature with a JPEG prefix is not accepted as PNG, and guards index bounds safely.
        Assert.Null(ImageFileInspector.DetectContentType([0x00, 0xFF, 0xD8, 0xFF, 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]));
    }

    [Fact]
    public void ImageFileInspector_allows_only_supported_content_types_and_canonical_extensions()
    {
        Assert.True(ImageFileInspector.IsAllowedContentType("image/jpeg"));
        Assert.True(ImageFileInspector.IsAllowedContentType("image/png"));
        Assert.True(ImageFileInspector.IsAllowedContentType("image/webp"));
        // Content-type comparisons are case-insensitive.
        Assert.True(ImageFileInspector.IsAllowedContentType("IMAGE/PNG"));
        Assert.False(ImageFileInspector.IsAllowedContentType("image/gif"));
        Assert.False(ImageFileInspector.IsAllowedContentType("image/svg+xml"));
        Assert.False(ImageFileInspector.IsAllowedContentType("text/plain"));
        Assert.False(ImageFileInspector.IsAllowedContentType("application/octet-stream"));
        Assert.False(ImageFileInspector.IsAllowedContentType(""));
        Assert.False(ImageFileInspector.IsAllowedContentType(null));

        Assert.Equal(".jpg", ImageFileInspector.GetExtension("image/jpeg"));
        Assert.Equal(".jpg", ImageFileInspector.GetExtension("IMAGE/JPEG"));
        Assert.Equal(".png", ImageFileInspector.GetExtension("image/png"));
        Assert.Equal(".webp", ImageFileInspector.GetExtension("image/webp"));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageFileInspector.GetExtension("image/gif"));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageFileInspector.GetExtension(""));
    }

    [Fact]
    public void ImageFileInspector_requires_the_file_extension_to_match_the_declared_type()
    {
        Assert.True(ImageFileInspector.IsExtensionConsistent("image/jpeg", "photo.jpg"));
        Assert.True(ImageFileInspector.IsExtensionConsistent("image/jpeg", "photo.JPEG"));
        Assert.True(ImageFileInspector.IsExtensionConsistent("image/png", "evidence.PNG"));
        Assert.True(ImageFileInspector.IsExtensionConsistent("image/webp", "snapshot.webp"));
        // Only the final extension matters; embedded dots and directories are irrelevant.
        Assert.True(ImageFileInspector.IsExtensionConsistent("image/png", "../../archive.2026.photo.png"));
        Assert.True(ImageFileInspector.IsExtensionConsistent("IMAGE/PNG", "photo.png"));

        // Mismatched, missing or unknown combinations are rejected.
        Assert.False(ImageFileInspector.IsExtensionConsistent("image/png", "photo.jpg"));
        Assert.False(ImageFileInspector.IsExtensionConsistent("image/png", "photo.jpeg"));
        Assert.False(ImageFileInspector.IsExtensionConsistent("image/jpeg", "photo.png"));
        Assert.False(ImageFileInspector.IsExtensionConsistent("image/jpeg", "photo.webp"));
        Assert.False(ImageFileInspector.IsExtensionConsistent("image/webp", "photo.jpg"));
        Assert.False(ImageFileInspector.IsExtensionConsistent("image/png", "photo"));
        Assert.False(ImageFileInspector.IsExtensionConsistent("image/png", "photo.png.exe"));
        Assert.False(ImageFileInspector.IsExtensionConsistent("image/png", ".png"));
        Assert.False(ImageFileInspector.IsExtensionConsistent("image/png", null));
        Assert.False(ImageFileInspector.IsExtensionConsistent("image/gif", "photo.gif"));
        Assert.False(ImageFileInspector.IsExtensionConsistent("", "photo.png"));

        Assert.Equal(20 * 1024 * 1024, ImageFileInspector.MaxAllowedBytesHardCap);
    }

    // ---------------------------------------------------------------------
    // Pagination / query helpers
    // ---------------------------------------------------------------------

    private sealed record SampleQuery : PagedQuery;

    [Fact]
    public void PagedQuery_normalizes_page_page_size_and_sort_direction()
    {
        Assert.Equal(1, new SampleQuery().NormalizedPage);
        Assert.Equal(PagedQuery.DefaultPageSize, new SampleQuery().NormalizedPageSize);
        Assert.False(new SampleQuery().SortDescending);

        Assert.Equal(1, new SampleQuery { Page = 0 }.NormalizedPage);
        Assert.Equal(1, new SampleQuery { Page = -10 }.NormalizedPage);
        Assert.Equal(4, new SampleQuery { Page = 4 }.NormalizedPage);

        Assert.Equal(PagedQuery.DefaultPageSize, new SampleQuery { PageSize = 0 }.NormalizedPageSize);
        Assert.Equal(PagedQuery.DefaultPageSize, new SampleQuery { PageSize = -3 }.NormalizedPageSize);
        Assert.Equal(25, new SampleQuery { PageSize = 25 }.NormalizedPageSize);
        Assert.Equal(PagedQuery.MaxPageSize, new SampleQuery { PageSize = PagedQuery.MaxPageSize }.NormalizedPageSize);
        Assert.Equal(PagedQuery.MaxPageSize, new SampleQuery { PageSize = 5000 }.NormalizedPageSize);

        Assert.True(new SampleQuery { SortDirection = "desc" }.SortDescending);
        Assert.True(new SampleQuery { SortDirection = "DESC" }.SortDescending);
        Assert.False(new SampleQuery { SortDirection = "asc" }.SortDescending);
        Assert.False(new SampleQuery { SortDirection = "descending" }.SortDescending);
        Assert.False(new SampleQuery { SortDirection = null }.SortDescending);
    }

    [Fact]
    public void PagedResult_computes_page_metadata_and_maps_items()
    {
        var page = PagedResult<int>.Create([1, 2], page: 2, pageSize: 2, totalCount: 5);
        Assert.Equal(5, page.TotalCount);
        Assert.Equal(3, page.TotalPages);
        Assert.True(page.HasPreviousPage);
        Assert.True(page.HasNextPage);

        var lastPage = PagedResult<int>.Create([5], page: 3, pageSize: 2, totalCount: 5);
        Assert.True(lastPage.HasPreviousPage);
        Assert.False(lastPage.HasNextPage);

        var firstPage = PagedResult<int>.Create([1, 2], page: 1, pageSize: 2, totalCount: 5);
        Assert.False(firstPage.HasPreviousPage);
        Assert.True(firstPage.HasNextPage);

        var empty = PagedResult<int>.Create([], page: 1, pageSize: 10, totalCount: 0);
        Assert.Equal(0, empty.TotalPages);
        Assert.False(empty.HasNextPage);
        Assert.False(empty.HasPreviousPage);

        // A zero page size never divides by zero.
        var degenerate = PagedResult<int>.Create([1], page: 1, pageSize: 0, totalCount: 1);
        Assert.Equal(0, degenerate.TotalPages);
        Assert.False(degenerate.HasNextPage);

        var mapped = page.Map(value => $"#{value * 10}");
        Assert.Equal(["#10", "#20"], mapped.Items);
        Assert.Equal(2, mapped.Page);
        Assert.Equal(2, mapped.PageSize);
        Assert.Equal(5, mapped.TotalCount);
        Assert.Equal(3, mapped.TotalPages);
    }
}
