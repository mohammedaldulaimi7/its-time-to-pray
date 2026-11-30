using ItsTimeToPray.Core.Hijri;
using Xunit;

namespace ItsTimeToPray.Core.Tests;

public class HijriDateConverterTests
{
    [Fact]
    public void Convert_ProducesPlausibleHijriYear()
    {
        var converter = new HijriDateConverter();
        var (year, month, day) = converter.Convert(new DateTime(2026, 11, 14));

        Assert.InRange(year, 1447, 1449);
        Assert.InRange(month, 1, 12);
        Assert.InRange(day, 1, 30);
    }

    [Fact]
    public void Format_Arabic_ContainsArabicScript()
    {
        var converter = new HijriDateConverter();
        var formatted = converter.Format(new DateTime(2026, 11, 14), "ar");

        Assert.NotEmpty(formatted);
        Assert.True(formatted.Any(c => c >= '\u0600' && c <= '\u06FF'),
            "Arabic Hijri date should contain Arabic characters.");
    }

    [Fact]
    public void Format_English_ContainsLatinScript()
    {
        var converter = new HijriDateConverter();
        var formatted = converter.Format(new DateTime(2026, 11, 14), "en");

        Assert.NotEmpty(formatted);
        Assert.True(formatted.Any(char.IsAsciiLetter),
            "English Hijri date should contain Latin letters.");
        Assert.DoesNotContain<char>(formatted, c => c >= '\u0600' && c <= '\u06FF');
    }

    [Fact]
    public void AdjustmentDays_ChangeTheResult()
    {
        var converter = new HijriDateConverter();
        var date = new DateTime(2026, 11, 14);
        var (y0, m0, d0) = converter.Convert(date);

        converter.AdjustmentDays = 1;
        var (y1, m1, d1) = converter.Convert(date);

        // One adjustment day must move the date forward by a day (or roll the month).
        Assert.True(
            (d1 == d0 + 1 && m1 == m0 && y1 == y0) || (d1 == 1 && (m1 == m0 + 1 || (m1 == 1 && m0 == 12))),
            $"Expected +1 day shift, got {y0}-{m0}-{d0} -> {y1}-{m1}-{d1}");
    }

    [Theory]
    [InlineData(-10, -2)]
    [InlineData(-3, -2)]
    [InlineData(0, 0)]
    [InlineData(2, 2)]
    [InlineData(9, 2)]
    public void AdjustmentDays_AreClampedToValidRange(int requested, int expected)
    {
        var converter = new HijriDateConverter(requested);
        Assert.Equal(expected, converter.AdjustmentDays);
    }

    [Fact]
    public void Format_UsesTheAdjustedCalendar()
    {
        var date = new DateTime(2026, 11, 14);
        var plain = new HijriDateConverter(0).Format(date, "en");
        var shifted = new HijriDateConverter(1).Format(date, "en");
        Assert.NotEqual(plain, shifted);
    }

    [Fact]
    public void Convert_UsesTheUmmAlQuraTable()
    {
        // The same calendar Al-awail shows (ISLAMIC_UMALQURA): the day
        // Al-awail and the user's own note call 1 Ramadan 1448.
        var converter = new HijriDateConverter();

        Assert.Equal((1448, 9, 1), converter.Convert(new DateTime(2027, 2, 8)));
        Assert.Equal((1448, 6, 20), converter.Convert(new DateTime(2026, 11, 30)));
    }

    [Fact]
    public void ToGregorian_IsTheInverseOfConvert()
    {
        var converter = new HijriDateConverter();

        Assert.Equal(new DateTime(2027, 2, 8), converter.ToGregorian(1448, 9, 1));

        var shifted = new HijriDateConverter(1);
        Assert.Equal(new DateTime(2027, 2, 7), shifted.ToGregorian(1448, 9, 1));
        Assert.Equal((1448, 9, 1), shifted.Convert(new DateTime(2027, 2, 7)));
    }
}
