using ItsTimeToPray.Core.Content;
using Xunit;

namespace ItsTimeToPray.Core.Tests;

/// <summary>
/// The embedded content database (16 sections: Friday, Monday/Thursday
/// fasting, a Ramadan day and night, one section per occasion, and one
/// section per sacred month — Muharram, Rajab, Dhul-Qi'dah and Dhul-Hijjah
/// — read from the plain-text advice files) and the picker's priority —
/// advice, then hadith, then verse, then the advice alone — with the
/// recent-items exclusion that keeps two opens from repeating.
/// </summary>
public class ContentTests
{
    private static readonly string[] ExpectedSections =
    [
        "friday", "fasting", "ramadanDay", "ramadanNight", "newYear", "ashura",
        "mawlid", "isra", "shaban", "arafah", "eidFitr", "eidAdha",
        "muharram", "rajab", "dhulQidah", "dhulHijjah",
    ];

    // --- ContentCatalog ----------------------------------------------------

    [Fact]
    public void Catalog_LoadsEveryExpectedSection()
    {
        var ids = ContentCatalog.SectionIds;

        foreach (var id in ExpectedSections)
            Assert.Contains(id, ids);
        Assert.Equal(ExpectedSections.Length, ids.Count);
    }

    [Fact]
    public void Catalog_UnknownSection_ReturnsNull()
    {
        Assert.Null(ContentCatalog.Section("no-such-section"));
    }

    [Fact]
    public void Catalog_EverySection_HasAtLeastOneAdvice()
    {
        foreach (var id in ExpectedSections)
        {
            var section = ContentCatalog.Section(id);
            Assert.NotNull(section);
            Assert.False(section!.IsEmpty, $"section '{id}' is empty");
            Assert.True(section.Tips.Count > 0, $"section '{id}' has no advice");
        }
    }

    [Fact]
    public void Catalog_IdsAreUniqueAcrossTheDatabase()
    {
        var all = ExpectedSections
            .Select(id => ContentCatalog.Section(id)!)
            .SelectMany(section => section.AllIds)
            .ToArray();

        Assert.Equal(all.Length, all.Distinct().Count());
    }

    [Fact]
    public void Catalog_EveryItem_IsFullyTranslated()
    {
        foreach (var id in ExpectedSections)
        foreach (var item in SectionPool(id))
        {
            Assert.False(string.IsNullOrWhiteSpace(item.Arabic), $"{item.Id} has no Arabic text");
            Assert.False(string.IsNullOrWhiteSpace(item.English), $"{item.Id} has no English text");
        }
    }

    // --- MonthTips (the plain-text advice files) --------------------------

    [Fact]
    public void MonthTips_EverySacredMonth_HoldsAdviceForTheWholeMonth()
    {
        foreach (var id in new[] { "muharram", "rajab", "dhulQidah", "dhulHijjah" })
        {
            var section = ContentCatalog.Section(id);

            Assert.NotNull(section);
            Assert.True(section!.Tips.Count >= 30,
                $"section '{id}' holds only {section.Tips.Count} advices");
        }
    }

    [Fact]
    public void MonthTips_RamadanFile_JoinsBothTheDayAndTheNightSection()
    {
        var day = ContentCatalog.Section("ramadanDay")!;
        var night = ContentCatalog.Section("ramadanNight")!;

        Assert.Contains(day.Tips, tip => tip.Id.StartsWith("ramday-t"));
        Assert.Contains(night.Tips, tip => tip.Id.StartsWith("ramnight-t"));
    }

    private static IEnumerable<ContentItem> SectionPool(string id)
    {
        var section = ContentCatalog.Section(id)!;
        return section.Tips.Concat(section.Hadiths).Concat(section.Verses);
    }

    // --- ContentPicker -----------------------------------------------------

    [Fact]
    public void Picker_AlwaysReturnsAnAdviceFromThatSection()
    {
        foreach (var id in ExpectedSections)
        {
            var section = ContentCatalog.Section(id)!;
            var picked = ContentPicker.Pick(section, null, new Random(7));

            Assert.Contains(picked.Tip, section.Tips);
        }
    }

    [Fact]
    public void Picker_PrefersAHadith_WhenTheSectionHasOne()
    {
        foreach (var id in new[] { "friday", "ramadanDay", "mawlid", "eidAdha" })
        {
            var section = ContentCatalog.Section(id)!;
            var picked = ContentPicker.Pick(section, null, new Random(3));

            Assert.NotNull(picked.Extra);
            Assert.Equal(PickedContent.Hadith, picked.ExtraKind);
            Assert.Contains(picked.Extra, section.Hadiths);
        }
    }

    [Fact]
    public void Picker_FallsBackToAVerse_WhenNoHadithIsAvailable()
    {
        var section = new ContentSection
        {
            Id = "manual",
            Tips = [new ContentItem("t1", "نص", "text")],
            Verses = [new ContentItem("v1", "آية", "verse")],
        };

        var picked = ContentPicker.Pick(section, null, new Random(1));

        Assert.Equal(PickedContent.Verse, picked.ExtraKind);
        Assert.Equal("v1", picked.Extra!.Id);
    }

    [Fact]
    public void Picker_AdviceAlone_WhenNothingElseExists()
    {
        var section = new ContentSection
        {
            Id = "tips-only",
            Tips = [new ContentItem("t1", "نص", "text"), new ContentItem("t2", "نص آخر", "other")],
        };

        var picked = ContentPicker.Pick(section, null, new Random(2));

        Assert.Null(picked.Extra);
        Assert.Null(picked.ExtraKind);
        Assert.Contains(picked.Tip, section.Tips);
    }

    [Fact]
    public void Picker_SkipsRecentlyShown_Advice()
    {
        var section = new ContentSection
        {
            Id = "manual",
            Tips =
            [
                new ContentItem("t1", "أول", "first"),
                new ContentItem("t2", "ثاني", "second"),
                new ContentItem("t3", "ثالث", "third"),
            ],
        };

        // Every recent list that contains t1 and t2 must yield t3.
        var picked = ContentPicker.Pick(section, ["t1", "t2"], new Random(0));

        Assert.Equal("t3", picked.Tip.Id);
    }

    [Fact]
    public void Picker_SkipsRecentlyShown_HadithAndVerse()
    {
        var section = new ContentSection
        {
            Id = "manual",
            Tips = [new ContentItem("t1", "نص", "text")],
            Hadiths = [new ContentItem("h1", "حديث", "hadith"), new ContentItem("h2", "حديث آخر", "other")],
            Verses = [new ContentItem("v1", "آية", "verse")],
        };

        // Both hadiths are excluded → the verse becomes the extra.
        var picked = ContentPicker.Pick(section, ["h1", "h2"], new Random(5));

        Assert.Equal(PickedContent.Verse, picked.ExtraKind);
        Assert.Equal("v1", picked.Extra!.Id);
    }

    [Fact]
    public void Picker_UsesTheWholePool_WhenEverythingIsExcluded()
    {
        var section = ContentCatalog.Section("eidAdha")!;
        var everything = section.AllIds.ToArray();

        var picked = ContentPicker.Pick(section, everything, new Random(9));

        Assert.Contains(picked.Tip, section.Tips);
    }

    [Fact]
    public void Picker_TwoPicksInARow_DoNotRepeatTheAdvice()
    {
        var section = ContentCatalog.Section("friday")!;
        var recent = new List<string>();

        var first = ContentPicker.Pick(section, recent, new Random(11));
        recent.Add(first.Tip.Id);
        if (first.Extra is not null)
            recent.Add(first.Extra.Id);

        var second = ContentPicker.Pick(section, recent, new Random(11));

        Assert.NotEqual(first.Tip.Id, second.Tip.Id);
    }
}
