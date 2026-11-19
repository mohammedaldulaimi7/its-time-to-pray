using ItsTimeToPray.Core.Adhans;
using Xunit;

namespace ItsTimeToPray.Core.Tests;

/// <summary>
/// The Arabic display table for the online adhan catalog: every catalog id
/// must resolve to Arabic text, unknown ids must fall back to the caller's
/// Latin text, and locations must translate ("Unknown" becomes empty).
/// </summary>
public class AdhanNamesArTests
{
    // A representative sample of the 32-entry catalog, covering every
    // location kind (translated place, "Unknown") and the muezzin != name
    // cases (id2, id 22/23, id 26 where the source muezzin is "Unknown").
    public static TheoryData<string, string> KnownIds => new()
    {
        { "1a014366658c", "عبد الباسط عبد الصمد" },   // name = muezzin, Egypt
        { "54944191e2e2", "علي بن أحمد ملا" },         // Mecca, Saudi Arabia
        { "f5370aa1a7e2", "ياسر الدوسري" },            // Saudi Arabia
        { "0bf83c80b583", "رابح بن دارة الجزائري" },    // Algeria
        { "495dea4f4ea5", "حمزة المجالي" },            // Jordan
        { "8bd66fa73ff9", "محمد صلاح الدين كبارا" },    // Lebanon
        { "e6ced81e9955", "ناصر العبيد 2" },           // name != muezzin
        { "525b55254e29", "بديع جادو 1" },             // name != muezzin
        { "a56ded8b4a29", "أذان 26" },                 // source muezzin "Unknown"
        { "d55c09c3357c", "فايز عبد السلام" },         // location "Unknown"
    };

    [Theory]
    [MemberData(nameof(KnownIds))]
    public void TryGet_ResolvesArabicName_ForKnownId(string id, string expectedName)
    {
        Assert.True(AdhanNamesAr.TryGet(id, out var name, out _));
        Assert.Equal(expectedName, name);
        Assert.False(string.IsNullOrWhiteSpace(name));
    }

    [Theory]
    [MemberData(nameof(KnownIds))]
    public void TryGet_ArabicTextHasNoLatinLetters_ForKnownId(string id, string _)
    {
        Assert.True(AdhanNamesAr.TryGet(id, out var name, out var muezzin));
        Assert.DoesNotContain(name, c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z');
        // The "Athan 26" entry has no muezzin in the source; everything else does.
        if (id != "a56ded8b4a29")
            Assert.DoesNotContain(muezzin, c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z');
    }

    [Fact]
    public void TryGet_ReturnsMuezzin_WhenMuezzinDiffersFromName()
    {
        Assert.True(AdhanNamesAr.TryGet("e6ced81e9955", out _, out var muezzin));
        Assert.Equal("ناصر العبيد", muezzin);

        Assert.True(AdhanNamesAr.TryGet("525b55254e29", out _, out muezzin));
        Assert.Equal("بديع جادو", muezzin);
    }

    [Fact]
    public void TryGet_ReturnsEmptyMuezzin_ForEntryWithoutMuezzin()
    {
        Assert.True(AdhanNamesAr.TryGet("a56ded8b4a29", out _, out var muezzin));
        Assert.Equal(string.Empty, muezzin);
    }

    [Fact]
    public void TryGet_ReturnsFalse_ForUnknownId()
    {
        Assert.False(AdhanNamesAr.TryGet("ffffffffffff", out var name, out var muezzin));
        Assert.Equal(string.Empty, name);
        Assert.Equal(string.Empty, muezzin);
    }

    [Fact]
    public void TryGet_ReturnsFalse_ForNullOrEmptyId()
    {
        Assert.False(AdhanNamesAr.TryGet("", out _, out _));
        Assert.False(AdhanNamesAr.TryGet(null!, out _, out _));
    }

    [Theory]
    [InlineData("Egypt", "مصر")]
    [InlineData("Mecca, Saudi Arabia", "مكة المكرمة، السعودية")]
    [InlineData("Saudi Arabia", "السعودية")]
    [InlineData("Algeria", "الجزائر")]
    [InlineData("Jordan", "الأردن")]
    [InlineData("Lebanon", "لبنان")]
    public void Location_TranslatesKnownPlaces(string latin, string expected)
    {
        Assert.Equal(expected, AdhanNamesAr.Location(latin));
    }

    [Fact]
    public void Location_ReturnsEmpty_ForUnknownMarker()
    {
        Assert.Equal(string.Empty, AdhanNamesAr.Location("Unknown"));
    }

    [Fact]
    public void Location_PassesThroughUntranslatedText()
    {
        // A future catalog location not in the table keeps its Latin text
        // rather than disappearing from the UI.
        Assert.Equal("Iraq", AdhanNamesAr.Location("Iraq"));
    }

    [Fact]
    public void Location_ReturnsEmpty_ForNull()
    {
        Assert.Equal(string.Empty, AdhanNamesAr.Location(null));
    }

    [Fact]
    public void Table_CoversEveryCatalogId()
    {
        // The API payload saved during development (32 entries) — the table
        // must not silently miss an id when the catalog is updated.
        string[] allIds =
        [
            "1a014366658c", "54944191e2e2", "f5370aa1a7e2", "8c052a5edec1",
            "cd17c7200df5", "0bf83c80b583", "45299e6a8a68", "e6ced81e9955",
            "495dea4f4ea5", "c5c12e0cdba9", "8bd66fa73ff9", "c3460e1ab635",
            "af79859edca6", "3d8ef25160a8", "290f81d9a73b", "f30b7631d625",
            "8e9025f379f2", "8ea93508d061", "edc62005fb50", "6df79edd050f",
            "651e00a18442", "525b55254e29", "f0c14e23d534", "097fd8491db6",
            "12cd996ece7f", "a56ded8b4a29", "08008b8fec6c", "83e17f5db5a7",
            "7a837173da2c", "cb51ad2c0c7e", "e9bb86af0d30", "d55c09c3357c",
        ];

        Assert.Equal(32, allIds.Length);
        foreach (var id in allIds)
        {
            Assert.True(AdhanNamesAr.TryGet(id, out var name, out _), $"missing id {id}");
            Assert.False(string.IsNullOrWhiteSpace(name), $"empty name for {id}");
        }
    }
}
