using ItsTimeToPray.Core.Models;

namespace ItsTimeToPray.Core.Calculations;

/// <summary>
/// Direction and distance to the Kaaba, for the Qibla panel.
///
/// Both numbers are pure geometry from the user's coordinates — no sensor,
/// no network, no table of cities. The bearing is the initial great-circle
/// heading (what a compass must show at the starting point), and the
/// distance is the haversine arc length, which is why standing in Makkah
/// reports exactly zero rather than a rounding sliver.
/// </summary>
public static class QiblaCalculator
{
    /// <summary>Kaaba (King Abdul Aziz Gate coordinates), the Qibla target.</summary>
    public const double KaabaLatitude = 21.4225;

    public const double KaabaLongitude = 39.8262;

    /// <summary>Mean Earth radius used by the haversine formula, in km.</summary>
    private const double EarthRadiusKm = 6371.0;

    public static GeoCoordinates Kaaba => new(KaabaLatitude, KaabaLongitude);

    /// <summary>
    /// Initial bearing from <paramref name="from"/> to the Kaaba, in degrees
    /// clockwise from true north, always inside [0, 360). Standing on the
    /// Kaaba itself the direction is undefined, so 0 is returned rather than
    /// a number produced by dividing zero by zero.
    /// </summary>
    public static double BearingDegrees(GeoCoordinates from)
    {
        if (IsSamePoint(from, Kaaba))
            return 0;

        var phi1 = ToRadians(from.Latitude);
        var phi2 = ToRadians(KaabaLatitude);
        var deltaLambda = ToRadians(KaabaLongitude - from.Longitude);

        var y = Math.Sin(deltaLambda) * Math.Cos(phi2);
        var x = Math.Cos(phi1) * Math.Sin(phi2)
              - Math.Sin(phi1) * Math.Cos(phi2) * Math.Cos(deltaLambda);

        var bearing = ToDegrees(Math.Atan2(y, x));
        return (bearing + 360) % 360;
    }

    /// <summary>Great-circle distance to the Kaaba in kilometres, ≥ 0.</summary>
    public static double DistanceKm(GeoCoordinates from)
    {
        if (IsSamePoint(from, Kaaba))
            return 0;

        var phi1 = ToRadians(from.Latitude);
        var phi2 = ToRadians(KaabaLatitude);
        var deltaPhi = phi2 - phi1;
        var deltaLambda = ToRadians(KaabaLongitude - from.Longitude);

        var a = Math.Sin(deltaPhi / 2) * Math.Sin(deltaPhi / 2)
              + Math.Cos(phi1) * Math.Cos(phi2)
              * Math.Sin(deltaLambda / 2) * Math.Sin(deltaLambda / 2);

        // Round-off can push 'a' a hair past 1 for near-antipodal points;
        // clamp so the square root stays real instead of returning NaN.
        a = Math.Clamp(a, 0, 1);

        var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        return EarthRadiusKm * c;
    }

    /// <summary>
    /// Smallest turn, in degrees, that takes <paramref name="heading"/> to
    /// <paramref name="target"/>: positive means turn right, negative left.
    /// Always inside (−180, 180], so "turn around" is never expressed as a
    /// 359° correction.
    /// </summary>
    public static double RelativeTurnDegrees(double heading, double target)
    {
        var diff = (NormalizeDegrees(target - heading) + 180) % 360 - 180;
        return diff <= -180 ? 180 : diff;
    }

    /// <summary>True when the two positions are the same point on the globe.</summary>
    private static bool IsSamePoint(GeoCoordinates a, GeoCoordinates b) =>
        Math.Abs(a.Latitude - b.Latitude) < 1e-9
        && Math.Abs(a.Longitude - b.Longitude) < 1e-9;

    private static double NormalizeDegrees(double degrees) =>
        ((degrees % 360) + 360) % 360;

    private static double ToRadians(double degrees) => degrees * Math.PI / 180;

    private static double ToDegrees(double radians) => radians * 180 / Math.PI;
}
