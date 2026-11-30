using ItsTimeToPray.Core.Personalization;
using Xunit;

namespace ItsTimeToPray.Core.Tests;

/// <summary>
/// Naming and gendered addressing: the greeting key per part of day and
/// gender, the vocative name prefix, and the masculine/feminine
/// "don't forget" tail on today's fast.
/// </summary>
public class AddressingTests
{
    // --- GreetingKey -------------------------------------------------------

    [Theory]
    [InlineData(true, Addressing.Male, "ar", "Greeting_Morning_M")]
    [InlineData(false, Addressing.Male, "ar", "Greeting_Evening_M")]
    [InlineData(true, Addressing.Female, "ar", "Greeting_Morning_F")]
    [InlineData(false, Addressing.Female, "ar", "Greeting_Evening_F")]
    public void GreetingKey_Arabic_PicksTheGenderedForm(
        bool morning, string gender, string language, string expected)
    {
        Assert.Equal(expected, Addressing.GreetingKey(morning, gender, language));
    }

    [Theory]
    [InlineData(true, "")]
    [InlineData(false, "")]
    [InlineData(true, "nonsense")]
    public void GreetingKey_ArabicWithoutKnownGender_IsNeutral(bool morning, string gender)
    {
        var period = morning ? "Greeting_Morning" : "Greeting_Evening";
        Assert.Equal(period, Addressing.GreetingKey(morning, gender, "ar"));
    }

    [Fact]
    public void GreetingKey_English_IgnoresGender()
    {
        // English has no gendered forms — the name alone goes into the line.
        Assert.Equal("Greeting_Morning", Addressing.GreetingKey(true, Addressing.Female, "en"));
        Assert.Equal("Greeting_Evening", Addressing.GreetingKey(false, Addressing.Male, "en"));
    }

    // --- IsGreetingMorning -------------------------------------------------

    [Theory]
    [InlineData(0, 0, true)]   // 00:00 — the greeting switches to morning here
    [InlineData(2, 30, true)]  // the small hours are still "good morning"
    [InlineData(11, 59, true)]  // the last minute before noon
    [InlineData(12, 0, false)]  // noon flips to "good evening"
    [InlineData(14, 0, false)]  // the afternoon example the user gave
    [InlineData(23, 59, false)] // the last minute of the day
    public void IsGreetingMorning_UsesTheNoonClock(int hour, int minute, bool expected)
    {
        var localNow = new DateTime(2026, 12, 1, hour, minute, 0);

        Assert.Equal(expected, Addressing.IsGreetingMorning(localNow));
    }

    // --- Personalize -------------------------------------------------------

    [Fact]
    public void Personalize_Arabic_PrefixesTheVocative()
    {
        var text = Addressing.Personalize(
            "اليوم صيام الاثنين والخميس", "محمد", "", "ar", remindToday: false);

        Assert.Equal("يا محمد، اليوم صيام الاثنين والخميس", text);
    }

    [Fact]
    public void Personalize_English_PrefixesTheName()
    {
        var text = Addressing.Personalize(
            "Today's fast: Monday and Thursday", "Mohamed PC", "", "en", remindToday: false);

        Assert.Equal("Mohamed PC, Today's fast: Monday and Thursday", text);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Personalize_EmptyName_ChangesNothing(string name)
    {
        var body = "اليوم صيام الاثنين والخميس";

        // No gender either, so the only possible change would be the name.
        Assert.Equal(body, Addressing.Personalize(body, name, "", "ar", remindToday: true));
    }

    [Theory]
    [InlineData(Addressing.Male, " — لا تنسَ")]
    [InlineData(Addressing.Female, " — لا تنسي")]
    public void Personalize_TodaysFast_GetsTheGenderedTail(string gender, string expected)
    {
        var text = Addressing.Personalize(
            "اليوم صيام الاثنين والخميس", "محمد", gender, "ar", remindToday: true);

        Assert.Equal($"يا محمد، اليوم صيام الاثنين والخميس{expected}", text);
    }

    [Fact]
    public void Personalize_EnglishTail_HasOneForm()
    {
        var text = Addressing.Personalize(
            "Today's fast: Monday and Thursday", "Mohamed", Addressing.Female, "en", true);

        Assert.Equal("Mohamed, Today's fast: Monday and Thursday — don't forget", text);
    }

    [Fact]
    public void Personalize_WithoutNameOrGender_StaysPlain()
    {
        var body = "غدًا صيام الاثنين والخميس";

        Assert.Equal(body, Addressing.Personalize(body, "", "", "ar", remindToday: true));
    }

    [Fact]
    public void Personalize_NoTail_WhenTheFastIsNotToday()
    {
        var body = "غدًا صيام الاثنين والخميس";
        var text = Addressing.Personalize(body, "محمد", Addressing.Male, "ar", remindToday: false);

        Assert.Equal("يا محمد، " + body, text);
    }
}
