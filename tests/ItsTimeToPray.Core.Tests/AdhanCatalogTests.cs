using System.Text.Json;
using ItsTimeToPray.Core.Adhans;
using Xunit;

namespace ItsTimeToPray.Core.Tests;

public class AdhanCatalogTests
{
    private const string Sample = """
        {"count":3,"athans":[
          {"id":"1a014366658c","name":"Abdulbasit Abdusamad","muezzin":"Abdulbasit Abdusamad","location":"Egypt","audioUrl":"/api/v1/athan/1a014366658c"},
          {"id":"54944191e2e2","name":"Ali Ibn Ahmad Mala","muezzin":"Ali Ibn Ahmad Mala","location":"Mecca, Saudi Arabia","audioUrl":"/api/v1/athan/54944191e2e2"},
          {"id":"f5370aa1a7e2","name":"Yasser Al-Dosari","muezzin":"Yasser Al-Dosari","location":"Saudi Arabia","audioUrl":"/api/v1/athan/f5370aa1a7e2"}
        ]}
        """;

    [Fact]
    public void Parse_ReturnsAllEntries_WithFields()
    {
        var entries = AdhanCatalog.Parse(Sample);

        Assert.Equal(3, entries.Count);
        Assert.Equal("1a014366658c", entries[0].Id);
        Assert.Equal("Abdulbasit Abdusamad", entries[0].Name);
        Assert.Equal("Egypt", entries[0].Location);
        Assert.Equal("Mecca, Saudi Arabia", entries[1].Location);
    }

    [Fact]
    public void Parse_SkipsEntriesWithoutId()
    {
        var entries = AdhanCatalog.Parse(
            """{"athans":[{"name":"no id here","muezzin":"x"},{"id":"abc","name":"kept"}]}""");

        Assert.Single(entries);
        Assert.Equal("abc", entries[0].Id);
        Assert.Equal("kept", entries[0].Name);
    }

    [Fact]
    public void Parse_ReturnsEmpty_WhenPayloadHasNoAthans()
    {
        Assert.Empty(AdhanCatalog.Parse("""{"count":0}"""));
        Assert.Empty(AdhanCatalog.Parse("""[]"""));
        Assert.Empty(AdhanCatalog.Parse("""{"athans":"not-an-array"}"""));
    }

    [Fact]
    public void Parse_ToleratesMissingDisplayFields()
    {
        var entries = AdhanCatalog.Parse("""{"athans":[{"id":"only-id"}]}""");

        Assert.Single(entries);
        Assert.Equal(string.Empty, entries[0].Name);
        Assert.Equal(string.Empty, entries[0].Muezzin);
        Assert.Equal(string.Empty, entries[0].Location);
    }

    [Fact]
    public void Parse_Throws_OnMalformedJson_SoCallersCanReportIt()
    {
        Assert.ThrowsAny<JsonException>(() => AdhanCatalog.Parse("{not json"));
    }

    /// <summary>
    /// The host still lists three muezzins whose audio answers 404 while the
    /// rest answer 206 (probed 2026-12-02). Showing them produced rows that
    /// could only ever say "تعذر التشغيل", so Parse drops them and keeps the
    /// one entry that still plays.
    /// </summary>
    [Fact]
    public void Parse_DropsEntriesTheHostNoLongerServes()
    {
        var entries = AdhanCatalog.Parse("""
            {"athans":[
              {"id":"cb51ad2c0c7e","name":"Mansour Zahrany"},
              {"id":"1a014366658c","name":"Abdulbasit Abdusamad"},
              {"id":"e9bb86af0d30","name":"Mohamed Ramadan Saad"},
              {"id":"d55c09c3357c","name":"Fayez AbdulSalam"}
            ]}
            """);

        Assert.Single(entries);
        Assert.Equal("1a014366658c", entries[0].Id);
        Assert.Equal("Abdulbasit Abdusamad", entries[0].Name);
    }
}
