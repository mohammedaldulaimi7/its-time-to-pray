using ItsTimeToPray.Core.Adhans;
using Xunit;

namespace ItsTimeToPray.Core.Tests;

/// <summary>
/// The Fajr adhan table: the muezzins who call the dawn adhan (the only
/// recording that carries "الصلاة خير من النوم" before the closing
/// takbir), with usable ids, direct audio URLs and both display names.
/// </summary>
public class FajrAdhanCatalogTests
{
    [Fact]
    public void All_HoldsSeveralMuezzins() =>
        Assert.True(FajrAdhanCatalog.All.Count >= 5, "at least five Fajr muezzins");

    [Fact]
    public void All_IdsAreUniqueAndFileSafe()
    {
        var ids = FajrAdhanCatalog.All.Select(a => a.Id).ToList();

        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.All(ids, id => Assert.Matches(@"^fajr_[a-z0-9_]+$", id));
    }

    [Fact]
    public void All_PointsAtDirectHttpsMp3Files()
    {
        foreach (var adhan in FajrAdhanCatalog.All)
        {
            Assert.True(Uri.TryCreate(adhan.AudioUrl, UriKind.Absolute, out var uri),
                $"{adhan.Id}: absolute URL");
            Assert.Equal("https", uri!.Scheme);
            Assert.EndsWith(".mp3", uri.AbsolutePath, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void All_CarriesBothLanguagesOfTheMuezzinName()
    {
        foreach (var adhan in FajrAdhanCatalog.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(adhan.NameAr), $"{adhan.Id}: Arabic name");
            Assert.False(string.IsNullOrWhiteSpace(adhan.NameEn), $"{adhan.Id}: English name");
            Assert.False(string.IsNullOrWhiteSpace(adhan.LocationEn), $"{adhan.Id}: location");
        }
    }

    [Fact]
    public void All_IdsAreDistinctFromTheOnlineCatalogsPrayerWord() =>
        // Every table id starts with its own prefix, so a future API id can
        // never collide with a Fajr id (they share the adhans/ folder).
        Assert.All(FajrAdhanCatalog.All, a => Assert.StartsWith("fajr_", a.Id));

    [Theory]
    [InlineData("fajr_ali_mulla")]
    [InlineData("fajr_sunbul")]
    [InlineData("fajr_afasy")]
    public void TryGet_FindsTheFajrEntries(string id)
    {
        Assert.True(FajrAdhanCatalog.TryGet(id, out var adhan));
        Assert.Equal(id, adhan.Id);
        Assert.True(FajrAdhanCatalog.IsFajr(id));
        Assert.NotEmpty(FajrAdhanCatalog.AudioUrl(id));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1a014366658c")] // a general-catalog adhan is not a Fajr one
    public void TryGet_RejectsAnythingElse(string? id)
    {
        Assert.False(FajrAdhanCatalog.TryGet(id, out _));
        Assert.False(FajrAdhanCatalog.IsFajr(id));
        Assert.Equal(string.Empty, FajrAdhanCatalog.AudioUrl(id));
    }

    [Fact]
    public void Name_And_Location_FollowTheAskedLanguage()
    {
        var adhan = FajrAdhanCatalog.All[0];

        Assert.Equal(adhan.NameAr, adhan.Name(arabic: true));
        Assert.Equal(adhan.NameEn, adhan.Name(arabic: false));
        Assert.Equal(adhan.LocationAr, adhan.Location(arabic: true));
        Assert.Equal(adhan.LocationEn, adhan.Location(arabic: false));
    }
}
