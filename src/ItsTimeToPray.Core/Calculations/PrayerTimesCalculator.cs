using System.Globalization;
using ItsTimeToPray.Core.Models;

namespace ItsTimeToPray.Core.Calculations;

/// <summary>
/// Astronomical prayer-time calculator.
/// Implements the standard low-precision solar position algorithms used by the
/// well-known prayer-time libraries (adhan, PrayTimes.org), so results match
/// mainstream applications within a minute.
/// </summary>
public static class PrayerTimesCalculator
{
    /// <summary>Altitude of the sun at sunrise/sunset: sun radius + atmospheric refraction.</summary>
    private const double TwilightAltitude = -0.833;

    /// <summary>
    /// Calculates the prayer times of <paramref name="date"/> at the given coordinates.
    /// </summary>
    /// <param name="date">Local date to calculate for.</param>
    /// <param name="location">Latitude / longitude in decimal degrees.</param>
    /// <param name="utcOffsetHours">Time zone offset from UTC for that date (e.g. 3 for Riyadh, 5.5 for Karachi).</param>
    /// <param name="parameters">Method, Asr school, high-latitude rule and manual offsets.</param>
    public static PrayerTimes Calculate(
        DateOnly date,
        GeoCoordinates location,
        double utcOffsetHours,
        CalculationParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        if (!location.IsValid)
            throw new ArgumentOutOfRangeException(nameof(location), "Latitude/longitude out of range.");
        if (utcOffsetHours is < -14 or > 14)
            throw new ArgumentOutOfRangeException(nameof(utcOffsetHours), "Time zone offset out of range.");

        // Sun position evaluated at local solar noon of the requested day
        // (declination and the equation of time change so slowly that one
        // evaluation per day is accurate to well under a minute).
        var julianNoon = JulianDay(date) - utcOffsetHours / 24.0 + 0.5;
        var (declination, equationOfTime) = SunPosition(julianNoon);

        var latitude = location.Latitude;
        var longitude = location.Longitude;
        var method = parameters.Method;

        // Local clock time of solar noon (Dhuhr).
        var dhuhr = FixHour(12.0 + utcOffsetHours - longitude / 15.0 - equationOfTime);

        // --- Sunrise / sunset -------------------------------------------------
        double? sunrise = null;
        double? sunset = null;
        if (HourAngleHours(TwilightAltitude, latitude, declination) is { } twilightHours)
        {
            sunrise = dhuhr - twilightHours;
            sunset = dhuhr + twilightHours;
        }

        // --- Fajr --------------------------------------------------------------
        double? fajr = null;
        if (HourAngleHours(-method.FajrAngle, latitude, declination) is { } fajrHours)
            fajr = dhuhr - fajrHours;

        // --- Maghrib -----------------------------------------------------------
        double? maghrib;
        if (method.MaghribAngle is { } maghribAngle)
        {
            maghrib = HourAngleHours(-maghribAngle, latitude, declination) is { } maghribHours
                ? dhuhr + maghribHours
                : sunset;
        }
        else
        {
            maghrib = sunset;
        }

        // Some reference engines (Al-awail) derive sunset ~19 s later than we
        // do; without this the displayed minute flips one earlier than theirs
        // whenever the raw sunset lands in the last seconds before a minute.
        if (maghrib is not null && method.MaghribDelaySeconds != 0)
            maghrib += method.MaghribDelaySeconds / 3600.0;

        // --- Isha --------------------------------------------------------------
        double? isha;
        if (method.IshaIntervalMinutes is { } intervalMinutes)
        {
            isha = sunset is null ? null : sunset + intervalMinutes / 60.0;
        }
        else
        {
            isha = method.IshaAngle is { } ishaAngle
                && HourAngleHours(-ishaAngle, latitude, declination) is { } ishaHours
                ? dhuhr + ishaHours
                : null;
        }

        // --- Asr ---------------------------------------------------------------
        double? asr = null;
        var shadowFactor = parameters.Asr == AsrMethod.Hanafi ? 2.0 : 1.0;
        var asrAltitude = Rad2Deg(Math.Atan(
            1.0 / (shadowFactor + Math.Tan(Deg2Rad(Math.Abs(latitude - declination))))));
        if (HourAngleHours(asrAltitude, latitude, declination) is { } asrHours)
            asr = dhuhr + asrHours;

        // --- Sanity guards: discard times that fall outside the night ----------
        if (sunrise is not null)
        {
            if (fajr is not null && (fajr >= sunrise || fajr < 0)) fajr = null;
            if (isha is not null && (isha <= sunset || isha >= 24)) isha = null;
        }

        // --- High-latitude adjustment ------------------------------------------
        if (parameters.HighLatitudeRule == HighLatitudeRule.AngleBased
            && sunrise is not null && sunset is not null)
        {
            // Night length = 24h − day length; FixHour wraps the negative
            // difference into (0, 24). (Using sunset − sunrise here would give
            // the DAY length and produce times like 23:43 for Fajr.)
            var night = FixHour(sunrise.Value - sunset.Value);
            if (fajr is null)
                fajr = sunrise - night * (method.FajrAngle / 60.0);
            if (isha is null && method.IshaAngle is not null)
                isha = sunset + night * (method.IshaAngle.Value / 60.0);
        }

        // A rule can still push a time outside the current day — leave it undefined.
        if (fajr is not null && fajr < 0) fajr = null;
        if (isha is not null && isha >= 24) isha = null;

        var result = new PrayerTimes(
            date,
            ToTimeOfDay(fajr),
            ToTimeOfDay(sunrise),
            ToTimeOfDay(dhuhr),
            ToTimeOfDay(asr),
            ToTimeOfDay(maghrib),
            ToTimeOfDay(isha));

        // The method's own safety minutes first (e.g. Iraq's Diwan calendar),
        // then the user's manual adjustments on top.
        return result
            .WithOffsets(method.DefaultOffsets)
            .WithOffsets(parameters.Offsets);
    }

    // ---------------------------------------------------------------------------

    /// <summary>Julian day number at 00:00 UT of the given Gregorian date.</summary>
    internal static double JulianDay(DateOnly date)
    {
        var y = date.Year;
        var m = date.Month;
        var d = date.Day;
        if (m <= 2)
        {
            y -= 1;
            m += 12;
        }

        var a = y / 100;
        var b = 2 - a + a / 4;
        return Math.Floor(365.25 * (y + 4716)) + Math.Floor(30.6001 * (m + 1)) + d + b - 1524.5;
    }

    /// <summary>Solar declination (degrees) and equation of time (hours) at a Julian day.</summary>
    private static (double Declination, double EquationOfTimeHours) SunPosition(double julianDay)
    {
        var d = julianDay - 2451545.0;
        var g = FixAngle(357.529 + 0.98560028 * d);                       // mean anomaly
        var q = FixAngle(280.459 + 0.98564736 * d);                       // mean longitude
        var l = FixAngle(q + 1.915 * SinDeg(g) + 0.020 * SinDeg(2 * g));  // ecliptic longitude
        var e = 23.439 - 0.00000036 * d;                                  // obliquity of the ecliptic
        var rightAscension = Atan2Deg(CosDeg(e) * SinDeg(l), CosDeg(l));
        var equationOfTime = WrapTo12Hours(q / 15.0 - rightAscension / 15.0);
        var declination = AsinDeg(SinDeg(e) * SinDeg(l));
        return (declination, equationOfTime);
    }

    /// <summary>
    /// Hour angle (in hours from solar noon) at which the sun reaches
    /// <paramref name="altitudeDeg"/>. Null when the sun never reaches that altitude.
    /// </summary>
    private static double? HourAngleHours(double altitudeDeg, double latitudeDeg, double declinationDeg)
    {
        var cosH = (SinDeg(altitudeDeg) - SinDeg(latitudeDeg) * SinDeg(declinationDeg))
                   / (CosDeg(latitudeDeg) * CosDeg(declinationDeg));
        if (double.IsNaN(cosH) || cosH < -1.0 || cosH > 1.0)
            return null;
        return Rad2Deg(Math.Acos(cosH)) / 15.0;
    }

    private static TimeSpan? ToTimeOfDay(double? hours) =>
        hours is null ? null : TimeSpan.FromMinutes(FixHour(hours.Value) * 60.0);

    // --- Math helpers working in degrees --------------------------------------

    private static double Deg2Rad(double degrees) => degrees * Math.PI / 180.0;
    private static double Rad2Deg(double radians) => radians * 180.0 / Math.PI;
    private static double SinDeg(double degrees) => Math.Sin(Deg2Rad(degrees));
    private static double CosDeg(double degrees) => Math.Cos(Deg2Rad(degrees));
    private static double AsinDeg(double x) => Rad2Deg(Math.Asin(x));
    private static double Atan2Deg(double y, double x) => Rad2Deg(Math.Atan2(y, x));

    /// <summary>Normalizes an angle to [0, 360).</summary>
    private static double FixAngle(double angle) => angle - 360.0 * Math.Floor(angle / 360.0);

    /// <summary>Normalizes hours to [0, 24).</summary>
    private static double FixHour(double hours) => hours - 24.0 * Math.Floor(hours / 24.0);

    /// <summary>Normalizes hours to (-12, 12].</summary>
    private static double WrapTo12Hours(double hours) =>
        hours - 24.0 * Math.Floor((hours + 12.0) / 24.0);

    /// <summary>
    /// Formats a time of day for display with seconds ("5:12:03 ص", "05:12:03").
    /// The user asked to see the exact instant, so seconds are shown exactly as
    /// computed and never rounded up: published prayer-time tables truncate,
    /// so 06:46:40 must stay 06:46:40.
    /// </summary>
    public static string FormatTime(TimeSpan? time, string language, bool use24HourClock = false)
    {
        if (time is null) return "—";
        var total = (int)time.Value.TotalSeconds % 86400;
        var hours24 = total / 3600;
        var minutes = total / 60 % 60;
        var seconds = total % 60;

        if (use24HourClock || language != "ar")
            return $"{hours24:00}:{minutes:00}:{seconds:00}";

        // 12-hour clock with Arabic ص/م
        var period = hours24 < 12 ? "ص" : "م";
        var hours12 = hours24 % 12;
        if (hours12 == 0) hours12 = 12;
        return $"{hours12}:{minutes:00}:{seconds:00} {period}";
    }
}
