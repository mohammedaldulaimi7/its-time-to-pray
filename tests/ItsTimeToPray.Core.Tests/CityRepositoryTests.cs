using System.Globalization;
using ItsTimeToPray.Core.Cities;
using ItsTimeToPray.Core.Models;
using Xunit;

namespace ItsTimeToPray.Core.Tests;

public class CityRepositoryTests
{
    private readonly CityRepository _repository = new();

    [Fact]
    public void EmbeddedList_Loads_WithReasonableSize()
    {
        Assert.True(_repository.All.Count >= 250,
            $"Expected at least 250 cities, got {_repository.All.Count}.");
    }

    [Fact]
    public void AllCities_HaveCompleteData()
    {
        foreach (var city in _repository.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(city.Id), "id");
            Assert.False(string.IsNullOrWhiteSpace(city.NameAr), $"{city.Id} nameAr");
            Assert.False(string.IsNullOrWhiteSpace(city.NameEn), $"{city.Id} nameEn");
            Assert.False(string.IsNullOrWhiteSpace(city.CountryAr), $"{city.Id} countryAr");
            Assert.False(string.IsNullOrWhiteSpace(city.CountryEn), $"{city.Id} countryEn");
            Assert.False(string.IsNullOrWhiteSpace(city.TimeZoneId), $"{city.Id} tz");
            Assert.True(city.Latitude is >= -90 and <= 90, $"{city.Id} lat");
            Assert.True(city.Longitude is >= -180 and <= 180, $"{city.Id} lon");
        }
    }

    [Fact]
    public void AllTimeZoneIds_ExistOnThisSystem()
    {
        var missing = new List<string>();
        foreach (var city in _repository.All)
        {
            try
            {
                TimeZoneInfo.FindSystemTimeZoneById(city.TimeZoneId);
            }
            catch (TimeZoneNotFoundException)
            {
                missing.Add($"{city.Id}: {city.TimeZoneId}");
            }
            catch (InvalidTimeZoneException)
            {
                missing.Add($"{city.Id}: {city.TimeZoneId} (corrupt)");
            }
        }

        Assert.True(missing.Count == 0,
            "Unknown time zone ids: " + string.Join(", ", missing));
    }

    [Fact]
    public void Search_ByArabicName_FindsCity()
    {
        var results = _repository.Search("الرياض", "ar");
        Assert.Contains(results, c => c.Id == "riyadh");
    }

    [Fact]
    public void Search_ByEnglishName_FindsCity()
    {
        var results = _repository.Search("riyadh", "en");
        Assert.Contains(results, c => c.Id == "riyadh");
    }

    [Fact]
    public void Search_ByArabicCountry_FindsItsCities()
    {
        var results = _repository.Search("السعودية", "ar");
        Assert.True(results.Count >= 10, $"Expected Saudi cities, got {results.Count}.");
    }

    [Fact]
    public void Search_EmptyQuery_ReturnsEverything()
    {
        Assert.Equal(_repository.All.Count, _repository.Search("", "ar").Count);
        Assert.Equal(_repository.All.Count, _repository.Search(null, "en").Count);
    }

    [Fact]
    public void Search_PrefersPrefixMatches()
    {
        var results = _repository.Search("ج", "ar");
        Assert.NotEmpty(results);

        // Every prefix match ("ج…" in Arabic) must be listed before any other match.
        var prefixCount = results.Count(c => c.NameAr.StartsWith('ج'));
        Assert.True(prefixCount > 0, "Expected at least one city starting with ج.");
        Assert.All(results.Take(prefixCount), c => Assert.True(c.NameAr.StartsWith('ج')));
        Assert.Contains(results, c => c.Id == "jeddah");
    }

    [Fact]
    public void Countries_WithQuery_FiltersCountriesNotCities()
    {
        // Typing a country name must show that country row only - never a
        // flood of all its cities (the old behaviour crashed the picker).
        var arabic = _repository.Countries("ar", "العراق");
        Assert.Single(arabic);
        Assert.Equal("Iraq", arabic[0].Key);

        var english = _repository.Countries("en", "iraq");
        Assert.Contains(english, c => c.Key == "Iraq");

        Assert.Empty(_repository.Countries("en", "no-such-country-xyz"));
    }

    [Fact]
    public void CitiesOfCountry_WithQuery_StaysInsideThatCountry()
    {
        var results = _repository.CitiesOfCountry("Iraq", "ar", "مو");
        Assert.NotEmpty(results);
        Assert.All(results, c => Assert.Equal("Iraq", c.CountryEn));
        Assert.Contains(results, c => c.Id == "mosul");

        // A query that matches another country must return nothing here.
        Assert.Empty(_repository.CitiesOfCountry("Iraq", "ar", "الرياض"));
    }

    [Fact]
    public void FindNearest_ReturnsMakkah_ForMakkahCoordinates()
    {
        var nearest = _repository.FindNearest(new GeoCoordinates(21.4225, 39.8262));
        Assert.NotNull(nearest);
        Assert.Equal("makkah", nearest!.Id);
    }

    [Fact]
    public void FindById_Works()
    {
        Assert.NotNull(_repository.FindById("cairo"));
        Assert.Null(_repository.FindById("does-not-exist"));
        Assert.Null(_repository.FindById(null));
    }

    [Fact]
    public void Ids_AreUnique()
    {
        var duplicates = _repository.All
            .GroupBy(c => c.Id)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToList();

        Assert.True(duplicates.Count == 0, "Duplicate ids: " + string.Join(", ", duplicates));
    }

    [Fact]
    public void DisplayName_IsLocalized()
    {
        var riyadh = _repository.FindById("riyadh")!;
        Assert.Equal("الرياض, السعودية", riyadh.DisplayName("ar"));
        Assert.Equal("Riyadh, Saudi Arabia", riyadh.DisplayName("en"));
    }

    [Fact]
    public void Countries_AreDistinct_Sorted_And_CoverEveryCity()
    {
        var countries = _repository.Countries("en");

        // One row per country (the English country name must be unique),
        // and every city is counted exactly once.
        Assert.Equal(countries.Count, countries.Select(c => c.Key).Distinct().Count());
        Assert.Equal(_repository.All.Count, countries.Sum(c => c.CityCount));

        // Sorted alphabetically by localized name (same rule as the repository).
        var comparer = StringComparer.Create(CultureInfo.GetCultureInfo("en"), ignoreCase: true);
        var names = countries.Select(c => c.Name).ToList();
        Assert.Equal(names.OrderBy(n => n, comparer).ToList(), names);
    }

    [Fact]
    public void Countries_AreLocalized()
    {
        var arabic = _repository.Countries("ar");
        Assert.Contains(arabic, c => c.Key == "Iraq" && c.Name == "العراق");

        var english = _repository.Countries("en");
        Assert.Contains(english, c => c.Key == "Iraq" && c.Name == "Iraq");
    }

    [Fact]
    public void Countries_ArabicMode_EveryNameIsInArabicScript()
    {
        // No country may fall back to its English name in the Arabic picker.
        var arabic = _repository.Countries("ar");
        foreach (var country in arabic)
        {
            Assert.True(country.Name.Any(ch => ch >= '؀' && ch <= 'ۿ'),
                $"{country.Key} has no Arabic name: {country.Name}");
        }
    }

    [Fact]
    public void CitiesOfCountry_ReturnsOnlyThatCountry_Sorted()
    {
        var iraq = _repository.CitiesOfCountry("Iraq", "en");

        Assert.Equal(_repository.All.Count(c => c.CountryEn == "Iraq"), iraq.Count);
        Assert.True(iraq.Count >= 10, $"Expected Iraqi cities, got {iraq.Count}.");
        Assert.All(iraq, c => Assert.Equal("Iraq", c.CountryEn));
        Assert.Contains(iraq, c => c.Id == "mosul");

        var comparer = StringComparer.Create(CultureInfo.GetCultureInfo("en"), ignoreCase: true);
        var names = iraq.Select(c => c.NameEn).ToList();
        Assert.Equal(names.OrderBy(n => n, comparer).ToList(), names);
    }

    [Fact]
    public void CitiesOfCountry_UnknownKey_ReturnsEmpty()
    {
        Assert.Empty(_repository.CitiesOfCountry("NoSuchCountry", "en"));
    }
}
