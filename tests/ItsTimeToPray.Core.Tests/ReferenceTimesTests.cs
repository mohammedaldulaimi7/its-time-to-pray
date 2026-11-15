using System.Globalization;
using ItsTimeToPray.Core.Calculations;
using ItsTimeToPray.Core.Models;
using Xunit;

namespace ItsTimeToPray.Core.Tests;

/// <summary>
/// Accuracy gate against externally verified reference times from the Aladhan
/// prayer-times service (api.aladhan.com), fetched for the exact coordinates,
/// calculation method and Asr school used here. Every time must match the
/// reference within two minutes (the small remainder comes from Aladhan using
/// its own surveyed city point instead of the coordinates below).
/// </summary>
public class ReferenceTimesTests
{
    [Theory]
    // date,        lat,      lon,       utc, method,       fajr,   sunrise, dhuhr,  asr,    maghrib, isha
    [InlineData("2026-06-15", 21.4225, 39.8262, 3.0, "umm_al_qura", "04:10", "05:38", "12:21", "15:41", "19:04", "20:34")]
    [InlineData("2026-03-20", 30.0444, 31.2357, 2.0, "egyptian", "04:32", "05:59", "12:03", "15:29", "18:06", "19:24")]
    [InlineData("2026-06-21", 51.5074, -0.1278, 1.0, "mwl", "02:31", "04:43", "13:02", "17:25", "21:22", "23:27")]
    public void MatchesAladhanReference_WithinTwoMinutes(
        string date, double lat, double lon, double utcOffset, string methodId,
        string fajr, string sunrise, string dhuhr, string asr, string maghrib, string isha)
    {
        var times = PrayerTimesCalculator.Calculate(
            DateOnly.Parse(date, CultureInfo.InvariantCulture),
            new GeoCoordinates(lat, lon),
            utcOffset,
            new CalculationParameters { Method = CalculationMethods.FindById(methodId)! });

        AssertWithinTwoMinutes("Fajr", times.Fajr, fajr);
        AssertWithinTwoMinutes("Sunrise", times.Sunrise, sunrise);
        AssertWithinTwoMinutes("Dhuhr", times.Dhuhr, dhuhr);
        AssertWithinTwoMinutes("Asr", times.Asr, asr);
        AssertWithinTwoMinutes("Maghrib", times.Maghrib, maghrib);
        AssertWithinTwoMinutes("Isha", times.Isha, isha);
    }

    private static void AssertWithinTwoMinutes(string label, TimeSpan? actual, string expectedHhmm)
    {
        Assert.NotNull(actual);
        var expected = TimeSpan.Parse(expectedHhmm, CultureInfo.InvariantCulture);
        var delta = Math.Abs((actual!.Value - expected).TotalMinutes);
        // Times near midnight can wrap (e.g. 00:05 vs 23:55 = 10 min apart).
        var wrapped = 1440 - delta;
        Assert.True(Math.Min(delta, wrapped) <= 2,
            $"{label}: expected {expectedHhmm}, got {actual.Value:hh\\:mm} (Δ {delta:0.#} min).");
    }
}
