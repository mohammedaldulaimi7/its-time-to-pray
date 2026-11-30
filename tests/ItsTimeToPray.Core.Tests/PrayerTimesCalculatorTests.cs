using ItsTimeToPray.Core.Calculations;
using ItsTimeToPray.Core.Models;
using Xunit;

namespace ItsTimeToPray.Core.Tests;

public class PrayerTimesCalculatorTests
{
    private static readonly GeoCoordinates Makkah = new(21.4225, 39.8262);
    private static readonly GeoCoordinates Cairo = new(30.0444, 31.2357);
    private static readonly GeoCoordinates London = new(51.5074, -0.1278);

    private static string Format(TimeSpan? t) =>
        t is null ? "null" : $"{(int)t.Value.TotalHours:00}:{t.Value.Minutes:00}";

    // ------------------------------------------------------------------
    // Structural invariants (no external data needed)
    // ------------------------------------------------------------------

    [Theory]
    [InlineData("2026-06-15", 3.0, "makkah")]   // Makkah, summer
    [InlineData("2026-01-10", 3.0, "makkah")]   // Makkah, winter
    [InlineData("2026-03-20", 2.0, "cairo")]    // Cairo, equinox
    [InlineData("2026-09-23", 2.0, "cairo")]    // Cairo, equinox
    [InlineData("2026-12-21", 0.0, "london")]   // London, winter solstice
    [InlineData("2026-06-21", 1.0, "london")]   // London, summer solstice
    public void Times_ArePresent_AndInChronologicalOrder(string date, double utcOffset, string city)
    {
        var location = city switch
        {
            "makkah" => Makkah,
            "cairo" => Cairo,
            _ => London
        };

        var d = DateOnly.Parse(date);
        var times = PrayerTimesCalculator.Calculate(
            d, location, utcOffset,
            new CalculationParameters { Method = CalculationMethods.MuslimWorldLeague });

        Assert.NotNull(times.Fajr);
        Assert.NotNull(times.Sunrise);
        Assert.NotNull(times.Dhuhr);
        Assert.NotNull(times.Asr);
        Assert.NotNull(times.Maghrib);
        Assert.NotNull(times.Isha);

        Assert.True(times.Fajr < times.Sunrise, $"Fajr {Format(times.Fajr)} < Sunrise {Format(times.Sunrise)}");
        Assert.True(times.Sunrise < times.Dhuhr, $"Sunrise {Format(times.Sunrise)} < Dhuhr {Format(times.Dhuhr)}");
        Assert.True(times.Dhuhr < times.Asr, $"Dhuhr {Format(times.Dhuhr)} < Asr {Format(times.Asr)}");
        Assert.True(times.Asr < times.Maghrib, $"Asr {Format(times.Asr)} < Maghrib {Format(times.Maghrib)}");
        Assert.True(times.Maghrib < times.Isha, $"Maghrib {Format(times.Maghrib)} < Isha {Format(times.Isha)}");
    }

    [Fact]
    public void SolarNoon_IsMidpointOfSunriseAndSunset()
    {
        // Sunrise and sunset are symmetric around solar noon (within ~2 minutes).
        var times = PrayerTimesCalculator.Calculate(
            DateOnly.Parse("2026-03-20"), Cairo, 2.0,
            new CalculationParameters { Method = CalculationMethods.MuslimWorldLeague });

        var midpoint = (times.Sunrise!.Value.TotalMinutes + times.Maghrib!.Value.TotalMinutes) / 2;
        Assert.InRange(midpoint, times.Dhuhr!.Value.TotalMinutes - 2, times.Dhuhr!.Value.TotalMinutes + 2);
    }

    [Fact]
    public void Asr_Hanafi_IsLaterThan_Standard()
    {
        var date = DateOnly.Parse("2026-04-10");
        var standard = PrayerTimesCalculator.Calculate(
            date, Cairo, 2.0,
            new CalculationParameters { Method = CalculationMethods.MuslimWorldLeague, Asr = AsrMethod.Standard });
        var hanafi = PrayerTimesCalculator.Calculate(
            date, Cairo, 2.0,
            new CalculationParameters { Method = CalculationMethods.MuslimWorldLeague, Asr = AsrMethod.Hanafi });

        Assert.True(hanafi.Asr > standard.Asr,
            $"Hanafi Asr {Format(hanafi.Asr)} should be after Standard {Format(standard.Asr)}");
    }

    [Fact]
    public void UmmAlQura_Isha_IsExactly90MinutesAfterMaghrib()
    {
        var times = PrayerTimesCalculator.Calculate(
            DateOnly.Parse("2026-06-15"), Makkah, 3.0,
            new CalculationParameters { Method = CalculationMethods.UmmAlQura });

        var diff = times.Isha!.Value - times.Maghrib!.Value;
        Assert.Equal(90, diff.TotalMinutes);
    }

    [Fact]
    public void UmmAlQura_MethodParameters_AreCorrect()
    {
        var method = CalculationMethods.UmmAlQura;
        Assert.Equal(18.5, method.FajrAngle);
        Assert.Null(method.IshaAngle);
        Assert.Equal(90, method.IshaIntervalMinutes);
    }

    [Fact]
    public void Tehran_Maghrib_UsesItsOwnAngle()
    {
        var method = CalculationMethods.Tehran;
        Assert.Equal(17.7, method.FajrAngle);
        Assert.Equal(14.0, method.IshaAngle);
        Assert.Equal(4.5, method.MaghribAngle);
    }

    [Fact]
    public void IraqMethod_MatchesDiwanCalendar()
    {
        // The Iraqi Diwan of Awqaf uses MWL angles plus safety minutes,
        // verified against the user's official reference (Mosul 2026-11-17:
        // Dhuhr 11:57, Sunrise 06:44).
        var method = CalculationMethods.Iraq;
        Assert.Equal(18.0, method.FajrAngle);
        Assert.Equal(17.0, method.IshaAngle);
        Assert.Equal(5, method.DefaultOffsets.Dhuhr);
        Assert.Equal(-2, method.DefaultOffsets.Sunrise);
        Assert.Equal(3, method.DefaultOffsets.Asr);
        Assert.Equal(5, method.DefaultOffsets.Maghrib);
        Assert.Equal(19, method.MaghribDelaySeconds);
        Assert.Equal(0, method.DefaultOffsets.Fajr);
        Assert.Equal(0, method.DefaultOffsets.Isha);

        var date = DateOnly.Parse("2026-11-16");
        var plain = PrayerTimesCalculator.Calculate(date, Cairo, 2.0,
            new CalculationParameters { Method = CalculationMethods.MuslimWorldLeague });
        var iraq = PrayerTimesCalculator.Calculate(date, Cairo, 2.0,
            new CalculationParameters { Method = CalculationMethods.Iraq });

        // Same angles: Fajr and Isha are identical; only the safety minutes
        // shift Sunrise (−2), Dhuhr (+5), Asr (+3) and Maghrib (+5 + 19 s).
        // The 19 s (MaghribDelaySeconds) keeps the displayed minute aligned
        // with Al-awail's official Mosul table on minute-boundary days.
        Assert.Equal(plain.Fajr, iraq.Fajr);
        Assert.Equal(plain.Isha, iraq.Isha);
        Assert.Equal(plain.Sunrise!.Value.TotalMinutes - 2, iraq.Sunrise!.Value.TotalMinutes);
        Assert.Equal(plain.Dhuhr!.Value.TotalMinutes + 5, iraq.Dhuhr!.Value.TotalMinutes);
        Assert.Equal(plain.Asr!.Value.TotalMinutes + 3, iraq.Asr!.Value.TotalMinutes);
        Assert.Equal(
            plain.Maghrib!.Value.TotalMinutes + 5 + 19.0 / 60.0,
            iraq.Maghrib!.Value.TotalMinutes,
            2);
    }

    [Fact]
    public void IraqMethod_MaghribMinute_MatchesAwailOnBoundaryDay()
    {
        // Mosul 2026-11-30: the raw sunset 16:52:49 sits 11 seconds before the
        // next full minute. Al-awail's engine runs ~18 s later, so it shows
        // 4:58; without MaghribDelaySeconds ours would show 4:57:49 (the exact
        // "missing one minute" the user reported).
        var times = PrayerTimesCalculator.Calculate(
            DateOnly.Parse("2026-11-30"),
            new GeoCoordinates(36.335, 43.118),
            3.0,
            new CalculationParameters { Method = CalculationMethods.Iraq });

        Assert.NotNull(times.Maghrib);
        var totalMinutes = (int)times.Maghrib!.Value.TotalMinutes;
        Assert.Equal(16 * 60 + 58, totalMinutes); // 16:58:08
    }

    [Fact]
    public void IraqMethod_UserOffsetsStackOnTop()
    {
        var date = DateOnly.Parse("2026-11-16");
        var withUserOffset = PrayerTimesCalculator.Calculate(date, Cairo, 2.0,
            new CalculationParameters
            {
                Method = CalculationMethods.Iraq,
                Offsets = new PrayerOffsets { Dhuhr = 2 }
            });
        var methodOnly = PrayerTimesCalculator.Calculate(date, Cairo, 2.0,
            new CalculationParameters { Method = CalculationMethods.Iraq });

        // Method safety minutes (+5) and the user's manual offset (+2) add up.
        Assert.Equal(methodOnly.Dhuhr!.Value.TotalMinutes + 2, withUserOffset.Dhuhr!.Value.TotalMinutes);
    }

    [Theory]
    [InlineData(0.0)]   // no adjustment
    [InlineData(5.0)]   // +5 minutes
    [InlineData(-3.0)]  // −3 minutes
    public void ManualOffsets_ShiftFajrAndMaghrib(int offset)
    {
        var date = DateOnly.Parse("2026-05-01");
        var parameters = new CalculationParameters
        {
            Method = CalculationMethods.MuslimWorldLeague,
            Offsets = new PrayerOffsets { Fajr = offset, Maghrib = offset }
        };
        var plain = PrayerTimesCalculator.Calculate(date, Cairo, 2.0,
            new CalculationParameters { Method = CalculationMethods.MuslimWorldLeague });
        var adjusted = PrayerTimesCalculator.Calculate(date, Cairo, 2.0, parameters);

        Assert.Equal(plain.Fajr!.Value.TotalMinutes + offset, adjusted.Fajr!.Value.TotalMinutes);
        Assert.Equal(plain.Maghrib!.Value.TotalMinutes + offset, adjusted.Maghrib!.Value.TotalMinutes);
        // Sunrise is never adjusted.
        Assert.Equal(plain.Sunrise, adjusted.Sunrise);
    }

    [Fact]
    public void Offsets_WrapAroundMidnight()
    {
        var times = new PrayerTimes(
            DateOnly.Parse("2026-05-01"),
            fajr: new TimeSpan(4, 30, 0),
            sunrise: new TimeSpan(5, 45, 0),
            dhuhr: new TimeSpan(12, 15, 0),
            asr: new TimeSpan(15, 40, 0),
            maghrib: new TimeSpan(19, 0, 0),
            isha: new TimeSpan(23, 50, 0));

        var shifted = times.WithOffsets(new PrayerOffsets { Isha = 15 });
        Assert.Equal(new TimeSpan(0, 5, 0), shifted.Isha);
    }

    [Fact]
    public void JulianDay_KnownValues()
    {
        // JD at 0h UT on 2000-01-01 is 2451544.5 (J2000 epoch noon is 2451545.0).
        Assert.Equal(2451544.5, PrayerTimesCalculator.JulianDay(new DateOnly(2000, 1, 1)), 6);
        Assert.Equal(2461041.5, PrayerTimesCalculator.JulianDay(new DateOnly(2026, 1, 1)), 6);
    }

    // ------------------------------------------------------------------
    // Real-world ranges (broad sanity windows; exact values verified
    // separately against the Aladhan reference service).
    // ------------------------------------------------------------------

    [Fact]
    public void Makkah_June_UmmAlQura_TimesFallInExpectedRanges()
    {
        var times = PrayerTimesCalculator.Calculate(
            DateOnly.Parse("2026-06-15"), Makkah, 3.0,
            new CalculationParameters { Method = CalculationMethods.UmmAlQura });

        // Fajr (18.5°) in Makkah in June is around 04:00.
        Assert.InRange(times.Fajr!.Value.TotalHours, 3.5, 4.5);
        // Sunrise around 05:35.
        Assert.InRange(times.Sunrise!.Value.TotalHours, 5.2, 6.0);
        // Dhuhr shortly after 12:30.
        Assert.InRange(times.Dhuhr!.Value.TotalHours, 12.3, 12.7);
        // Maghrib around 19:00.
        Assert.InRange(times.Maghrib!.Value.TotalHours, 18.5, 19.5);
        // Isha = Maghrib + 90 min.
        Assert.InRange(times.Isha!.Value.TotalHours, 20.3, 21.2);
    }

    [Fact]
    public void London_December_MWL_TimesFallInExpectedRanges()
    {
        var times = PrayerTimesCalculator.Calculate(
            DateOnly.Parse("2026-12-21"), London, 0.0,
            new CalculationParameters { Method = CalculationMethods.MuslimWorldLeague });

        // Fajr around 06:15, sunrise 08:04, Dhuhr 12:01, sunset 15:53.
        Assert.InRange(times.Fajr!.Value.TotalHours, 5.9, 6.6);
        Assert.InRange(times.Sunrise!.Value.TotalHours, 7.8, 8.3);
        Assert.InRange(times.Dhuhr!.Value.TotalHours, 11.8, 12.2);
        Assert.InRange(times.Maghrib!.Value.TotalHours, 15.5, 16.2);
    }

    // ------------------------------------------------------------------
    // Extreme latitudes
    // ------------------------------------------------------------------

    [Fact]
    public void PolarSummer_DoesNotThrow_AndDhuhrExists()
    {
        var svalbard = new GeoCoordinates(78.2232, 15.6267); // ~78°N, midnight sun in June
        var times = PrayerTimesCalculator.Calculate(
            DateOnly.Parse("2026-06-21"), svalbard, 1.0,
            new CalculationParameters { Method = CalculationMethods.MuslimWorldLeague });

        Assert.NotNull(times.Dhuhr);
        Assert.NotNull(times.Asr);
        // Fajr/Isha may legitimately not exist; the calculator must not crash.
    }

    [Fact]
    public void HighLatitude_PolarNight_SunriseUndefined_ButFajrAndIshaExist()
    {
        var tromso = new GeoCoordinates(69.6492, 18.9553);
        var times = PrayerTimesCalculator.Calculate(
            DateOnly.Parse("2026-12-21"), tromso, 1.0,
            new CalculationParameters { Method = CalculationMethods.MuslimWorldLeague });

        // Midwinter above the Arctic Circle: the sun never rises …
        Assert.Null(times.Sunrise);
        // … but the 18°/17° twilights still occur, so Fajr and Isha are defined.
        Assert.NotNull(times.Fajr);
        Assert.NotNull(times.Isha);
    }

    [Fact]
    public void InvalidCoordinates_Throw()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PrayerTimesCalculator.Calculate(DateOnly.Parse("2026-01-01"),
                new GeoCoordinates(100, 0), 0, new CalculationParameters()));
    }

    // ------------------------------------------------------------------
    // Formatting
    // ------------------------------------------------------------------

    [Theory]
    [InlineData("ar", false, "5:12:00 ص")]
    [InlineData("en", false, "05:12:00")]
    [InlineData("en", true, "05:12:00")]
    [InlineData("ar", true, "05:12:00")]
    public void FormatTime_ProducesExpectedCulture(string language, bool use24, string expected)
    {
        var result = PrayerTimesCalculator.FormatTime(new TimeSpan(5, 12, 0), language, use24);
        Assert.Equal(expected, result);
    }

    [Fact]
    public void FormatTime_NullGivesDash()
    {
        Assert.Equal("—", PrayerTimesCalculator.FormatTime(null, "ar"));
    }

    [Theory]
    [InlineData(6, 46, 40, "en", "06:46:40")] // seconds are shown exactly, never rounded up
    [InlineData(6, 46, 59, "en", "06:46:59")]
    [InlineData(6, 47,  0, "en", "06:47:00")]
    [InlineData(6, 46, 40, "ar", "6:46:40 ص")] // 12-hour Arabic keeps the seconds too
    public void FormatTime_ShowsExactSecondsWithoutRoundingUp(int h, int m, int s, string language, string expected)
    {
        Assert.Equal(expected, PrayerTimesCalculator.FormatTime(new TimeSpan(h, m, s), language));
    }
}
