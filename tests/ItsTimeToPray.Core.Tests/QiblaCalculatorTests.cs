using ItsTimeToPray.Core.Calculations;
using ItsTimeToPray.Core.Models;
using Xunit;

namespace ItsTimeToPray.Core.Tests;

/// <summary>
/// Qibla geometry: the compass bearing to the Kaaba, the distance to it,
/// and the turn the user must make from where they already face.
///
/// Two facts shape these cases. Along the meridian — same longitude — the
/// path is due north/south, so the bearing is exactly 0 or 180. Along a
/// parallel — same latitude — it is NOT exactly 90/270: the great circle
/// bows toward the pole, so the bearing lands roughly 2° inside due
/// east/west. The city pins match the published values (London ≈ 119°,
/// Cairo ≈ 136°, New York ≈ 58.5°) so a sign slip or a swapped sin/cos
/// fails loudly.
/// </summary>
public class QiblaCalculatorTests
{
    private const double KaabaLat = QiblaCalculator.KaabaLatitude;
    private const double KaabaLon = QiblaCalculator.KaabaLongitude;

    private static readonly GeoCoordinates Kaaba = new(KaabaLat, KaabaLon);

    // --- Bearing -----------------------------------------------------------

    [Theory]
    [InlineData(KaabaLat + 10, KaabaLon, 180)] // north of the Kaaba → face south
    [InlineData(KaabaLat - 10, KaabaLon, 0)]   // south of the Kaaba → face north
    public void Bearing_OnTheSameMeridian_IsExact(double lat, double lon, double expected)
    {
        Assert.Equal(expected, QiblaCalculator.BearingDegrees(new GeoCoordinates(lat, lon)), 6);
    }

    [Theory]
    [InlineData(KaabaLat, KaabaLon + 10, 270, 272)] // east of the Kaaba → face west
    [InlineData(KaabaLat, KaabaLon - 10, 88, 90)]   // west of the Kaaba → face east
    public void Bearing_OnTheSameParallel_LandsWithinTwoDegreesOfDueEastOrWest(
        double lat, double lon, double low, double high)
    {
        // Same latitude, so the target lies along the parallel — but the
        // bearing reported is the great-circle one, which bows toward the
        // pole: due east of the Kaaba reads 88.17°, not exactly 90°.
        var bearing = QiblaCalculator.BearingDegrees(new GeoCoordinates(lat, lon));

        Assert.InRange(bearing, low, high);
    }

    [Theory]
    [InlineData(51.5074, -0.1278, 119.0)]  // London
    [InlineData(30.0444, 31.2357, 136.1)]  // Cairo
    [InlineData(40.7128, -74.0060, 58.5)]  // New York
    public void Bearing_KnownCities_MatchThePublishedQibla(
        double lat, double lon, double expected)
    {
        var bearing = QiblaCalculator.BearingDegrees(new GeoCoordinates(lat, lon));

        Assert.Equal(expected, bearing, 1);
    }

    [Fact]
    public void Bearing_FromTheKaaba_IsZeroRatherThanUndefined()
    {
        // No direction to report when standing on the target itself.
        Assert.Equal(0, QiblaCalculator.BearingDegrees(Kaaba));
    }

    [Theory]
    [InlineData(36.335, 43.118)]    // Mosul
    [InlineData(24.7136, 46.6753)]  // Riyadh
    [InlineData(55.2708, 25.1972)]  // Dubai (far north-east: wraps past 360)
    public void Bearing_AlwaysStaysInsideTheCompassCircle(double lat, double lon)
    {
        var bearing = QiblaCalculator.BearingDegrees(new GeoCoordinates(lat, lon));

        Assert.InRange(bearing, 0, 360);
    }

    // --- Distance ----------------------------------------------------------

    [Fact]
    public void Distance_FromTheKaaba_IsExactlyZero()
    {
        Assert.Equal(0, QiblaCalculator.DistanceKm(Kaaba));
    }

    [Fact]
    public void Distance_OneDegreeOfLatitudeAway_IsTheExpectedArcLength()
    {
        // 6371 km × π/180 = 111.19 km: one degree of meridian arc on the
        // sphere this calculator uses. Same longitude, so the haversine
        // collapses to a pure north-south arc — a precise, checkable value.
        var oneDegreeNorth = new GeoCoordinates(KaabaLat + 1, KaabaLon);

        Assert.Equal(111.19, QiblaCalculator.DistanceKm(oneDegreeNorth), 2);
    }

    [Fact]
    public void Distance_GrowsTheFurtherYouStandFromTheKaaba()
    {
        var nearer = QiblaCalculator.DistanceKm(new GeoCoordinates(KaabaLat + 1, KaabaLon));
        var further = QiblaCalculator.DistanceKm(new GeoCoordinates(KaabaLat + 5, KaabaLon));

        Assert.True(
            further > nearer,
            $"5° away ({further} km) should exceed 1° away ({nearer} km)");
    }

    [Fact]
    public void Distance_CairoIsCloserThanLondon()
    {
        var cairo = QiblaCalculator.DistanceKm(new GeoCoordinates(30.0444, 31.2357));
        var london = QiblaCalculator.DistanceKm(new GeoCoordinates(51.5074, -0.1278));

        Assert.True(london > cairo, $"London {london} should exceed Cairo {cairo}");
        Assert.True(cairo > 0, "Cairo is not on the Kaaba, so the distance must be positive");
    }

    // --- Relative turn -----------------------------------------------------

    [Theory]
    [InlineData(0, 90, 90)]    // face north, Qibla is east → turn right
    [InlineData(0, 270, -90)]  // face north, Qibla is west → turn left
    [InlineData(0, 180, 180)]  // behind you → the full half-turn, never −180
    [InlineData(350, 10, 20)]  // small correction across the north seam
    [InlineData(10, 350, -20)] // the same seam the other way
    [InlineData(180, 180, 0)]  // already facing the Qibla
    public void RelativeTurn_TakesTheShortestWayAround(
        double heading, double target, double expected)
    {
        Assert.Equal(expected, QiblaCalculator.RelativeTurnDegrees(heading, target), 6);
    }

    [Theory]
    [InlineData(0, 91)]
    [InlineData(45, 300)]
    [InlineData(200, 20)]
    public void RelativeTurn_NeverExceedsAHalfTurn(double heading, double target)
    {
        var turn = QiblaCalculator.RelativeTurnDegrees(heading, target);

        Assert.InRange(turn, -180, 180);
    }
}
