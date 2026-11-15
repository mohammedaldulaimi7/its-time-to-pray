using ItsTimeToPray.Core.Calculations;
using ItsTimeToPray.Core.Models;
using Xunit;

namespace ItsTimeToPray.Core.Tests;

public class NextPrayerFinderTests
{
    private static PrayerTimes Day(
        DateOnly date,
        TimeSpan fajr, TimeSpan sunrise, TimeSpan dhuhr,
        TimeSpan asr, TimeSpan maghrib, TimeSpan isha) =>
        new(date, fajr, sunrise, dhuhr, asr, maghrib, isha);

    private static readonly DateOnly Today = new(2026, 11, 14);
    private static readonly DateOnly Tomorrow = new(2026, 11, 15);

    private static readonly PrayerTimes TodayTimes = Day(Today,
        new TimeSpan(4, 40, 0), new TimeSpan(6, 5, 0), new TimeSpan(11, 50, 0),
        new TimeSpan(15, 10, 0), new TimeSpan(17, 35, 0), new TimeSpan(19, 5, 0));

    private static readonly PrayerTimes TomorrowTimes = Day(Tomorrow,
        new TimeSpan(4, 41, 0), new TimeSpan(6, 6, 0), new TimeSpan(11, 50, 0),
        new TimeSpan(15, 10, 0), new TimeSpan(17, 34, 0), new TimeSpan(19, 5, 0));

    [Fact]
    public void BeforeFajr_ReturnsTodaysFajr()
    {
        var now = new DateTime(2026, 11, 14, 3, 0, 0);
        var next = NextPrayerFinder.Find(now, TodayTimes, TomorrowTimes);

        Assert.NotNull(next);
        Assert.Equal(Prayer.Fajr, next!.Value.Prayer);
        Assert.Equal(new DateTime(2026, 11, 14, 4, 40, 0), next.Value.Time);
    }

    [Fact]
    public void BetweenPrayers_ReturnsNextPrayer()
    {
        var now = new DateTime(2026, 11, 14, 12, 30, 0);
        var next = NextPrayerFinder.Find(now, TodayTimes, TomorrowTimes);

        Assert.NotNull(next);
        Assert.Equal(Prayer.Asr, next!.Value.Prayer);
        Assert.Equal(new DateTime(2026, 11, 14, 15, 10, 0), next.Value.Time);
    }

    [Fact]
    public void AfterIsha_ReturnsTomorrowsFajr()
    {
        var now = new DateTime(2026, 11, 14, 21, 0, 0);
        var next = NextPrayerFinder.Find(now, TodayTimes, TomorrowTimes);

        Assert.NotNull(next);
        Assert.Equal(Prayer.Fajr, next!.Value.Prayer);
        Assert.Equal(new DateTime(2026, 11, 15, 4, 41, 0), next.Value.Time);
    }

    [Fact]
    public void ExactlyAtPrayerTime_IsNotNextAnymore()
    {
        var now = new DateTime(2026, 11, 14, 11, 50, 0);
        var next = NextPrayerFinder.Find(now, TodayTimes, TomorrowTimes);

        Assert.NotNull(next);
        Assert.Equal(Prayer.Asr, next!.Value.Prayer); // Dhuhr is "now", Asr is next
    }

    [Fact]
    public void CurrentPrayer_IsTheLastOneThatStarted()
    {
        var now = new DateTime(2026, 11, 14, 16, 0, 0);
        var current = NextPrayerFinder.FindCurrent(now, TodayTimes);

        Assert.NotNull(current);
        Assert.Equal(Prayer.Asr, current!.Value.Prayer);
    }

    [Fact]
    public void BeforeFajr_NoCurrentPrayer()
    {
        var now = new DateTime(2026, 11, 14, 3, 0, 0);
        Assert.Null(NextPrayerFinder.FindCurrent(now, TodayTimes));
    }

    [Fact]
    public void Remaining_CountsDownToNextPrayer()
    {
        var now = new DateTime(2026, 11, 14, 14, 10, 0);
        var remaining = NextPrayerFinder.Remaining(now, TodayTimes, TomorrowTimes);

        Assert.NotNull(remaining);
        Assert.Equal(TimeSpan.FromMinutes(60), remaining.Value);
    }
}
