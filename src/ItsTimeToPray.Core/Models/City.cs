using System.Text.Json.Serialization;

namespace ItsTimeToPray.Core.Models;

/// <summary>A city from the built-in (offline) city list.</summary>
public sealed record City
{
    public string Id { get; init; } = "";
    public string NameAr { get; init; } = "";
    public string NameEn { get; init; } = "";
    public string CountryAr { get; init; } = "";
    public string CountryEn { get; init; } = "";

    [JsonPropertyName("lat")]
    public double Latitude { get; init; }

    [JsonPropertyName("lon")]
    public double Longitude { get; init; }

    /// <summary>IANA time zone id (handles daylight saving time automatically).</summary>
    [JsonPropertyName("tz")]
    public string TimeZoneId { get; init; } = "";

    public GeoCoordinates Coordinates => new(Latitude, Longitude);

    public string LocalizedName(string language) =>
        language == "ar" ? NameAr : NameEn;

    public string LocalizedCountry(string language) =>
        language == "ar" ? CountryAr : CountryEn;

    public string DisplayName(string language) =>
        $"{LocalizedName(language)}, {LocalizedCountry(language)}";

    public static City Create(
        string id, string nameAr, string nameEn, string countryAr, string countryEn,
        double latitude, double longitude, string timeZoneId) =>
        new()
        {
            Id = id,
            NameAr = nameAr,
            NameEn = nameEn,
            CountryAr = countryAr,
            CountryEn = countryEn,
            Latitude = latitude,
            Longitude = longitude,
            TimeZoneId = timeZoneId
        };
}
