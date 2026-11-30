using ItsTimeToPray.Core.Athkar;
using ItsTimeToPray.Core.Occasions;
using Xunit;

namespace ItsTimeToPray.Core.Tests;

/// <summary>
/// The occasion chain (Ramadan → Eid al-Fitr → Eid al-Adha → next
/// Ramadan), the countdown unit split and the sunnah-fast finder. All
/// expected dates come from the Umm al-Qura table — the calendar
/// Al-awail shows (ISLAMIC_UMALQURA).
/// </summary>
public class OccasionTests
{
    // --- OccasionCalculator ------------------------------------------------

    [Fact]
    public void Next_BeforeRamadan_PointsAtRamadanStart()
    {
        var occasion = OccasionCalculator.Next(new DateTime(2026, 11, 30));

        Assert.Equal(OccasionKind.Ramadan, occasion.Kind);
        Assert.Equal(new DateOnly(2027, 2, 8), occasion.Date); // Monday
    }

    [Fact]
    public void Next_DuringRamadan_PointsAtEidFitr()
    {
        var occasion = OccasionCalculator.Next(new DateTime(2027, 2, 20));

        Assert.Equal(OccasionKind.EidAlFitr, occasion.Kind);
        Assert.Equal(new DateOnly(2027, 3, 9), occasion.Date);
    }

    [Fact]
    public void Next_OnRamadanStartDay_PointsAtEidFitr()
    {
        // On 1 Ramadan itself the countdown has moved on to Eid al-Fitr.
        var occasion = OccasionCalculator.Next(new DateTime(2027, 2, 8));

        Assert.Equal(OccasionKind.EidAlFitr, occasion.Kind);
        Assert.Equal(new DateOnly(2027, 3, 9), occasion.Date);
    }

    [Fact]
    public void Next_AfterEidFitr_PointsAtEidAdha()
    {
        var occasion = OccasionCalculator.Next(new DateTime(2027, 3, 15));

        Assert.Equal(OccasionKind.EidAlAdha, occasion.Kind);
        Assert.Equal(new DateOnly(2027, 5, 16), occasion.Date);
    }

    [Fact]
    public void Next_OnEidFitrDay_PointsAtEidAdha()
    {
        var occasion = OccasionCalculator.Next(new DateTime(2027, 3, 9));

        Assert.Equal(OccasionKind.EidAlAdha, occasion.Kind);
        Assert.Equal(new DateOnly(2027, 5, 16), occasion.Date);
    }

    [Fact]
    public void Next_AfterEidAdha_PointsAtNextRamadan()
    {
        var occasion = OccasionCalculator.Next(new DateTime(2027, 5, 20));

        Assert.Equal(OccasionKind.Ramadan, occasion.Kind);
        Assert.Equal(new DateOnly(2028, 1, 28), occasion.Date);
    }

    [Theory]
    [InlineData(1, 2027, 2, 7)]   // adjustment +1 → one day earlier
    [InlineData(-1, 2027, 2, 9)]  // adjustment −1 → one day later
    [InlineData(0, 2027, 2, 8)]
    public void Next_HonoursHijriAdjustment(int adjustment, int y, int m, int d)
    {
        var occasion = OccasionCalculator.Next(new DateTime(2026, 11, 30), adjustment);

        Assert.Equal(OccasionKind.Ramadan, occasion.Kind);
        Assert.Equal(new DateOnly(y, m, d), occasion.Date);
    }

    // --- CountdownBreakdown ------------------------------------------------

    [Fact]
    public void Breakdown_GregorianYear_SplitsCleanly()
    {
        // 2026-11-30 20:30 → 2027-01-01 00:00 = 1 month (to Dec 30) +
        // 1 day 3 h 30 min.
        var breakdown = CountdownBreakdown.From(
            new DateTime(2026, 11, 30, 20, 30, 0),
            new DateTime(2027, 1, 1, 0, 0, 0));

        Assert.Equal(new CountdownBreakdown(1, 0, 1, 3, 30, 0), breakdown);
    }

    [Fact]
    public void Breakdown_HijriYear_UsesHijriMonths()
    {
        // 2026-11-30 (20 Safar 1448) → 1 Muharram 1449 = 2027-06-06:
        // 6 Hijri months (to 20 Dhul-Hijjah = May 26) + 10 d 3 h 30 min.
        var breakdown = CountdownBreakdown.From(
            new DateTime(2026, 11, 30, 20, 30, 0),
            new DateTime(2027, 6, 6, 0, 0, 0),
            hijriMonths: true);

        Assert.Equal(new CountdownBreakdown(6, 1, 3, 3, 30, 0), breakdown);
    }

    [Fact]
    public void Breakdown_NegativeTarget_IsZeroed()
    {
        var breakdown = CountdownBreakdown.From(
            new DateTime(2027, 1, 1), new DateTime(2026, 1, 1));

        Assert.Equal(new CountdownBreakdown(0, 0, 0, 0, 0, 0), breakdown);
    }

    [Fact]
    public void Format_Arabic_UsesPluralRules()
    {
        var text = new CountdownBreakdown(1, 2, 3, 4, 5, 6).Format("ar");

        Assert.Equal("شهر، أسبوعان، 3 أيام، 4 ساعات، 5 دقائق، 6 ثوانٍ", text);
    }

    [Fact]
    public void Format_English_SkipsZeroUnits()
    {
        var text = new CountdownBreakdown(1, 0, 3, 0, 5, 0).Format("en");

        Assert.Equal("1 month, 3 days, 5 minutes", text);
    }

    [Fact]
    public void Format_AllZero_StillSaysSomething()
    {
        var text = new CountdownBreakdown(0, 0, 0, 0, 0, 0).Format("en");

        Assert.Equal("0 seconds", text);
    }

    [Theory]
    [InlineData(1, "ar", "يوم")]
    [InlineData(2, "ar", "يومين")] // after "بعد": accusative dual, not "يومان"
    [InlineData(3, "ar", "3 أيام")]
    [InlineData(11, "ar", "11 يومًا")]
    [InlineData(1, "en", "1 day")]
    [InlineData(4, "en", "4 days")]
    public void FormatDays_MatchesLanguage(int days, string language, string expected)
    {
        Assert.Equal(expected, CountdownBreakdown.FormatDays(days, language));
    }

    // --- SunnahFasting -----------------------------------------------------

    [Fact]
    public void Fasting_TodayMonday_ReturnsMondayThursday()
    {
        // 2026-11-30 is a Monday (20 Safar 1448 — neither a white day
        // nor a special date).
        var next = SunnahFasting.FindNext(new DateOnly(2026, 11, 30));

        Assert.NotNull(next);
        Assert.Equal(new DateOnly(2026, 11, 30), next!.Value.Date);
        Assert.Equal("FastingMonThu", next.Value.Key);
    }

    [Fact]
    public void Fasting_Friday_SkipsToMonday()
    {
        var next = SunnahFasting.FindNext(new DateOnly(2026, 12, 4)); // Friday

        Assert.NotNull(next);
        Assert.Equal(new DateOnly(2026, 12, 7), next!.Value.Date);
        Assert.Equal("FastingMonThu", next.Value.Key);
    }

    [Fact]
    public void Fasting_WhiteDayOnMonday_PrefersWhiteDays()
    {
        // 2026-11-23 = 13 Safar 1448 and a Monday: the specific occasion
        // wins over the weekly one.
        Assert.Equal("FastingBidh", SunnahFasting.KeyFor(new DateOnly(2026, 11, 23)));
    }

    [Fact]
    public void Fasting_DuringRamadan_SaysRamadan()
    {
        Assert.Equal("FastingRamadan", SunnahFasting.KeyFor(new DateOnly(2027, 2, 20)));
    }

    [Fact]
    public void Fasting_AshuraAndArafah_AreRecognised()
    {
        // 10 Muharram 1449 = 2027-06-15; 9 Dhul-Hijjah 1448 = 2027-05-15.
        Assert.Equal("FastingAshura", SunnahFasting.KeyFor(new DateOnly(2027, 6, 15)));
        Assert.Equal("FastingArafah", SunnahFasting.KeyFor(new DateOnly(2027, 5, 15)));
    }

    // --- AthkarCatalog -----------------------------------------------------

    [Fact]
    public void Athkar_MorningWindow_FollowsFajrToDhuhr()
    {
        var fajr = new TimeSpan(5, 30, 0);
        var dhuhr = new TimeSpan(11, 56, 0);

        Assert.True(AthkarCatalog.IsMorning(new DateTime(2026, 11, 30, 6, 0, 0), fajr, dhuhr));
        Assert.True(AthkarCatalog.IsMorning(new DateTime(2026, 11, 30, 11, 55, 0), fajr, dhuhr));
        Assert.False(AthkarCatalog.IsMorning(new DateTime(2026, 11, 30, 5, 29, 0), fajr, dhuhr));
        Assert.False(AthkarCatalog.IsMorning(new DateTime(2026, 11, 30, 11, 56, 0), fajr, dhuhr));
    }

    [Fact]
    public void Athkar_MorningWindow_FallsBackToClock()
    {
        Assert.True(AthkarCatalog.IsMorning(new DateTime(2026, 11, 30, 7, 0, 0), null, null));
        Assert.False(AthkarCatalog.IsMorning(new DateTime(2026, 11, 30, 3, 0, 0), null, null));
    }

    [Fact]
    public void Athkar_Pick_ReturnsAnItemOfThatPeriod()
    {
        var morning = AthkarCatalog.Pick(true, new Random(42));
        var evening = AthkarCatalog.Pick(false, new Random(42));

        Assert.Contains(morning, AthkarCatalog.Morning);
        Assert.Contains(evening, AthkarCatalog.Evening);
        Assert.Equal(8, AthkarCatalog.Morning.Count);
        Assert.Equal(8, AthkarCatalog.Evening.Count);
    }
}
