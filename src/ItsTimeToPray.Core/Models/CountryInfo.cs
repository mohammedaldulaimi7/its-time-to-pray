namespace ItsTimeToPray.Core.Models;

/// <summary>
/// One country row of the two-level city picker: a stable key (the English
/// country name), the localized display name and how many cities the built-in
/// list holds for it.
/// </summary>
public sealed record CountryInfo(string Key, string Name, int CityCount);
