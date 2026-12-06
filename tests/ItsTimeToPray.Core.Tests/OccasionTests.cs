using ItsTimeToPray.Core.Athkar;
using ItsTimeToPray.Core.Occasions;
using Xunit;

namespace ItsTimeToPray.Core.Tests;

/// <summary>
/// The occasion chain (New Year → Ashura → Mawlid → Isra → mid-Sha'ban →
/// Ramadan → Eid al-Fitr → Arafah → Eid al-Adha), its phases (countdown,
/// greeting, Ramadan's daily track), the countdown unit split and the
/// sunnah-fast finder. All expected dates come from the Umm al-Qura table
/// — the calendar Al-awail shows (ISLAMIC_UMALQURA).
/// </summary>
public class OccasionTests
{
    // --- OccasionCalculator.Next -------------------------------------------

    [Fact]
    public void Next_MidYear_PointsAtIsra()
    {
        // 2026-11-30 falls in Jumada II 1448: the next stop of the chain
        // is 27 Rajab (Isra and Mi'raj), well before Ramadan.
        var occasion = OccasionCalculator.Next(new DateTime(2026, 11, 30));

        Assert.Equal(OccasionKind.Isra, occasion.Kind);
        Assert.Equal(new DateOnly(2027, 1, 5), occasion.Date);
    }

    [Fact]
    public void Next_AfterIsra_PointsAtMidShaaban()
    {
        var occasion = OccasionCalculator.Next(new DateTime(2027, 1, 10));

        Assert.Equal(OccasionKind.Shaban, occasion.Kind);
        Assert.Equal(new DateOnly(2027, 1, 23), occasion.Date);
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
        var occasion = OccasionCalculator.Next(new DateTime(2027, 2, 8));

        Assert.Equal(OccasionKind.EidAlFitr, occasion.Kind);
        Assert.Equal(new DateOnly(2027, 3, 9), occasion.Date);
    }

    [Fact]
    public void Next_AfterEidFitr_PointsAtArafah()
    {
        var occasion = OccasionCalculator.Next(new DateTime(2027, 3, 15));

        Assert.Equal(OccasionKind.Arafah, occasion.Kind);
        Assert.Equal(new DateOnly(2027, 5, 15), occasion.Date);
    }

    [Fact]
    public void Next_OnEidFitrDay_PointsAtArafah()
    {
        var occasion = OccasionCalculator.Next(new DateTime(2027, 3, 9));

        Assert.Equal(OccasionKind.Arafah, occasion.Kind);
        Assert.Equal(new DateOnly(2027, 5, 15), occasion.Date);
    }

    [Fact]
    public void Next_AfterEidAdha_PointsAtNextNewYear()
    {
        var occasion = OccasionCalculator.Next(new DateTime(2027, 5, 20));

        Assert.Equal(OccasionKind.NewYear, occasion.Kind);
        Assert.Equal(new DateOnly(2027, 6, 6), occasion.Date);
    }

    [Fact]
    public void Next_OnNewYearDay_PointsAtAshura()
    {
        var occasion = OccasionCalculator.Next(new DateTime(2027, 6, 6));

        Assert.Equal(OccasionKind.Ashura, occasion.Kind);
        Assert.Equal(new DateOnly(2027, 6, 15), occasion.Date);
    }

    [Fact]
    public void Next_OnAshuraDay_PointsAtMawlid()
    {
        var occasion = OccasionCalculator.Next(new DateTime(2027, 6, 15));

        Assert.Equal(OccasionKind.Mawlid, occasion.Kind);
        Assert.Equal(new DateOnly(2027, 8, 14), occasion.Date);
    }

    [Theory]
    [InlineData(1, 2027, 1, 4)]   // adjustment +1 → one day earlier
    [InlineData(-1, 2027, 1, 6)]  // adjustment −1 → one day later
    [InlineData(0, 2027, 1, 5)]
    public void Next_HonoursHijriAdjustment(int adjustment, int y, int m, int d)
    {
        var occasion = OccasionCalculator.Next(new DateTime(2026, 11, 30), adjustment);

        Assert.Equal(OccasionKind.Isra, occasion.Kind);
        Assert.Equal(new DateOnly(y, m, d), occasion.Date);
    }

    // --- OccasionCalculator.StateFor ---------------------------------------

    [Fact]
    public void StateFor_RamadanDayOne_GreetsAndCountsToFitr()
    {
        var state = OccasionCalculator.StateFor(new DateTime(2027, 2, 8));

        Assert.Equal(OccasionKind.Ramadan, state.Kind);
        Assert.Equal(OccasionPhase.Ramadan, state.Phase);
        Assert.Equal(1, state.RamadanDay);
        Assert.Equal(OccasionKind.EidAlFitr, state.Next.Kind);
        Assert.Equal(new DateOnly(2027, 3, 9), state.Next.Date);
    }

    [Fact]
    public void StateFor_DuringRamadan_TracksTheDay()
    {
        var state = OccasionCalculator.StateFor(new DateTime(2027, 2, 20));

        Assert.Equal(OccasionKind.Ramadan, state.Kind);
        Assert.Equal(OccasionPhase.Ramadan, state.Phase);
        Assert.Equal(13, state.RamadanDay);
        Assert.Equal(OccasionKind.EidAlFitr, state.Next.Kind);
    }

    [Theory]
    [InlineData(2027, 3, 9)]  // 1 Shawwal
    [InlineData(2027, 3, 10)] // 2 Shawwal
    [InlineData(2027, 3, 11)] // 3 Shawwal
    public void StateFor_EidFitrWindow_GreetsForThreeDays(int y, int m, int d)
    {
        var state = OccasionCalculator.StateFor(new DateTime(y, m, d));

        Assert.Equal(OccasionKind.EidAlFitr, state.Kind);
        Assert.Equal(OccasionPhase.Greeting, state.Phase);
        Assert.Equal(0, state.RamadanDay);
        Assert.Equal(OccasionKind.Arafah, state.Next.Kind);
    }

    [Fact]
    public void StateFor_AfterEidFitrWindow_CountsDownToArafah()
    {
        var state = OccasionCalculator.StateFor(new DateTime(2027, 3, 12));

        Assert.Equal(OccasionKind.Arafah, state.Kind);
        Assert.Equal(OccasionPhase.Countdown, state.Phase);
        Assert.Equal(new DateOnly(2027, 5, 15), state.Next.Date);
    }

    [Theory]
    [InlineData(2027, 5, 16)] // 10 Dhul-Hijjah
    [InlineData(2027, 5, 17)] // 11
    [InlineData(2027, 5, 18)] // 12
    [InlineData(2027, 5, 19)] // 13
    public void StateFor_EidAdhaWindow_GreetsForFourDays(int y, int m, int d)
    {
        var state = OccasionCalculator.StateFor(new DateTime(y, m, d));

        Assert.Equal(OccasionKind.EidAlAdha, state.Kind);
        Assert.Equal(OccasionPhase.Greeting, state.Phase);
        Assert.Equal(OccasionKind.NewYear, state.Next.Kind);
    }

    [Fact]
    public void StateFor_AfterEidAdhaWindow_CountsDownToNewYear()
    {
        var state = OccasionCalculator.StateFor(new DateTime(2027, 5, 20));

        Assert.Equal(OccasionKind.NewYear, state.Kind);
        Assert.Equal(OccasionPhase.Countdown, state.Phase);
        Assert.Equal(new DateOnly(2027, 6, 6), state.Next.Date);
    }

    [Fact]
    public void StateFor_SingleDayOccasion_GreetsOnlyThatDay()
    {
        var before = OccasionCalculator.StateFor(new DateTime(2027, 1, 4));
        var during = OccasionCalculator.StateFor(new DateTime(2027, 1, 5));
        var after = OccasionCalculator.StateFor(new DateTime(2027, 1, 6));

        Assert.Equal(OccasionPhase.Countdown, before.Phase);
        Assert.Equal(OccasionKind.Isra, before.Next.Kind);

        Assert.Equal(OccasionPhase.Greeting, during.Phase);
        Assert.Equal(OccasionKind.Isra, during.Kind);

        Assert.Equal(OccasionPhase.Countdown, after.Phase);
        Assert.Equal(OccasionKind.Shaban, after.Kind);
    }

    [Fact]
    public void StateFor_HonoursHijriAdjustment()
    {
        // With +1 the displayed Hijri date runs a day ahead, so the evening
        // before is already 1 Ramadan.
        var state = OccasionCalculator.StateFor(new DateTime(2027, 2, 7), hijriAdjustment: 1);

        Assert.Equal(OccasionPhase.Ramadan, state.Phase);
        Assert.Equal(1, state.RamadanDay);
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
        // 2026-11-30 is a Monday (neither a white day nor a special date).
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
