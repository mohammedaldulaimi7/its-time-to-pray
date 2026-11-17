using System.Text.Json;

namespace ItsTimeToPray.Core.Adhans;

/// <summary>One adhan offered by the online catalog (id + display fields).</summary>
public sealed record AdhanEntry(string Id, string Name, string Muezzin, string Location);

/// <summary>
/// Parses the adhan catalog JSON served by the download host.
/// Pure parsing only — the network lives in the app layer, so the calculator
/// core never touches the internet (privacy rule: prayer times stay offline).
/// </summary>
public static class AdhanCatalog
{
    /// <summary>
    /// Parses the host payload (<c>{"count":N,"athans":[{id,name,muezzin,location,…}]}</c>).
    /// Entries without an id are skipped; malformed JSON throws <see cref="JsonException"/>
    /// so the caller can distinguish "bad payload" from "empty list".
    /// </summary>
    public static IReadOnlyList<AdhanEntry> Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("athans", out var athans) ||
            athans.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<AdhanEntry>();
        }

        var entries = new List<AdhanEntry>();
        foreach (var item in athans.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
                continue;

            var id = String(item, "id");
            if (id.Length == 0)
                continue;

            entries.Add(new AdhanEntry(
                id,
                String(item, "name"),
                String(item, "muezzin"),
                String(item, "location")));
        }

        return entries;
    }

    private static string String(JsonElement item, string property) =>
        item.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
}
