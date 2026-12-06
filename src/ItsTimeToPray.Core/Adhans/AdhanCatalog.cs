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
    /// Ids the host still lists in its payload but no longer serves. Probed
    /// 2026-12-02: each of these three answers 404 to every audio request
    /// while the other 29 answer 206 audio/mpeg, and none of the three ships
    /// in the Windows package either — they are dead at the source, not on
    /// our side, and the payload is not ours to fix. A row for one of them
    /// could only ever fail with "تعذر التشغيل", so they are dropped here and
    /// the list keeps showing only muezzins that actually play.
    /// </summary>
    private static readonly HashSet<string> DeadIds = new(StringComparer.Ordinal)
    {
        "cb51ad2c0c7e", // Mansour Zahrany
        "e9bb86af0d30", // Mohamed Ramadan Saad
        "d55c09c3357c", // Fayez AbdulSalam
    };

    /// <summary>
    /// Parses the host payload (<c>{"count":N,"athans":[{id,name,muezzin,location,…}]}</c>).
    /// Entries without an id are skipped, as are the known-dead ones; malformed
    /// JSON throws <see cref="JsonException"/> so the caller can distinguish
    /// "bad payload" from "empty list".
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
            if (id.Length == 0 || DeadIds.Contains(id))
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
