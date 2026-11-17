using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using ItsTimeToPray.Core.Models;

namespace ItsTimeToPray.Core.Cities;

/// <summary>
/// Access to the city list embedded in the assembly. Everything works offline;
/// no data ever leaves the device.
/// </summary>
public sealed class CityRepository
{
    private readonly Lazy<IReadOnlyList<City>> _cities = new(Load);

    /// <summary>All cities, ordered as they appear in the data file.</summary>
    public IReadOnlyList<City> All => _cities.Value;

    public City? FindById(string? id) =>
        id is null ? null : All.FirstOrDefault(c => c.Id == id);

    /// <summary>
    /// Filters cities by a free-text query, matching either the Arabic or the English
    /// name of the city or country. An empty query returns everything.
    /// </summary>
    public IReadOnlyList<City> Search(string? query, string language)
    {
        query = query?.Trim() ?? "";
        if (query.Length == 0)
            return All;

        var matches = All
            .Where(c => Contains(c.NameAr, query)
                        || Contains(c.NameEn, query)
                        || Contains(c.CountryAr, query)
                        || Contains(c.CountryEn, query))
            .ToList();

        // Prefer cities whose localized name starts with the query.
        return matches
            .OrderBy(c => c.LocalizedName(language).StartsWith(query, StringComparison.CurrentCultureIgnoreCase) ? 0 : 1)
            .ThenBy(c => c.LocalizedName(language), StringComparer.CurrentCulture)
            .ToList();
    }

    /// <summary>
    /// Distinct countries of the list, sorted alphabetically by their localized
    /// name, each with the number of cities it holds (first level of the
    /// two-level city picker). An empty query returns every country.
    /// </summary>
    public IReadOnlyList<CountryInfo> Countries(string language, string? query = null)
    {
        var comparer = StringComparer.Create(
            CultureInfo.GetCultureInfo(language == "ar" ? "ar" : "en"), ignoreCase: true);

        query = query?.Trim() ?? "";

        return All
            .GroupBy(c => c.CountryEn)
            .Select(g => new CountryInfo(g.Key, g.First().LocalizedCountry(language), g.Count()))
            .Where(c => query.Length == 0
                        || Contains(c.Name, query)
                        || Contains(c.Key, query))
            .OrderBy(c => c.Name, comparer)
            .ToList();
    }

    /// <summary>
    /// The cities of one country (see <see cref="CountryInfo.Key"/>), sorted
    /// alphabetically by their localized name. An optional query narrows the
    /// list to the cities of that country whose localized name contains it.
    /// </summary>
    public IReadOnlyList<City> CitiesOfCountry(string countryKey, string language, string? query = null)
    {
        var comparer = StringComparer.Create(
            CultureInfo.GetCultureInfo(language == "ar" ? "ar" : "en"), ignoreCase: true);

        query = query?.Trim() ?? "";

        return All
            .Where(c => c.CountryEn == countryKey
                        && (query.Length == 0
                            || Contains(c.LocalizedName(language), query)
                            || Contains(c.NameAr, query)
                            || Contains(c.NameEn, query)))
            .OrderBy(c => c.LocalizedName(language), comparer)
            .ToList();
    }

    private static bool Contains(string source, string query) =>
        source.Contains(query, StringComparison.CurrentCultureIgnoreCase);

    /// <summary>The city closest to the given coordinates (used to label a GPS position).</summary>
    public City? FindNearest(GeoCoordinates coordinates)
    {
        City? nearest = null;
        var best = double.MaxValue;
        foreach (var city in All)
        {
            var distance = HaversineKm(
                coordinates.Latitude, coordinates.Longitude,
                city.Latitude, city.Longitude);
            if (distance < best)
            {
                best = distance;
                nearest = city;
            }
        }

        return nearest;
    }

    private static double HaversineKm(double lat1, double lon1, double lat2, double lon2)
    {
        const double earthRadiusKm = 6371.0;
        static double ToRad(double deg) => deg * Math.PI / 180.0;
        var dLat = ToRad(lat2 - lat1);
        var dLon = ToRad(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
                + Math.Cos(ToRad(lat1)) * Math.Cos(ToRad(lat2))
                * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return earthRadiusKm * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }

    private static IReadOnlyList<City> Load()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var resourceName = assembly.GetManifestResourceNames()
            .FirstOrDefault(n => n.EndsWith("cities.json", StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("Embedded resource 'cities.json' not found.");

        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Cannot open embedded resource '{resourceName}'.");

        var cities = JsonSerializer.Deserialize<List<City>>(stream, JsonOptions);
        return cities ?? [];
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };
}
