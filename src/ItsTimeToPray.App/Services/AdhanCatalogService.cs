using Microsoft.Maui.Storage;
using ItsTimeToPray.Core.Adhans;

namespace ItsTimeToPray.App.Services;

/// <summary>
/// Downloads adhan files from the online catalog.
/// The network is only ever used here — and only when the user explicitly
/// taps "download"/"refresh": prayer-time calculation never goes online.
/// Files live in AppDataDirectory/adhans/ so they keep working offline.
/// </summary>
public sealed class AdhanCatalogService
{
    private const string BaseUrl = "https://alfurqan.online";

    /// <summary>Long enough for a few MB on a slow line; the stream itself is what matters.</summary>
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(5) };

    private static string Dir => Path.Combine(FileSystem.AppDataDirectory, "adhans");

    private static string CachePath => Path.Combine(Dir, "catalog.json");

    /// <summary>File name of an adhan inside <see cref="Dir"/> (stable, derived from the id).</summary>
    public static string FileName(string id) => id + ".mp3";

    /// <summary>Absolute path of a downloaded adhan (may not exist yet).</summary>
    public static string PathFor(string id) => Path.Combine(Dir, FileName(id));

    /// <summary>
    /// Where a given id's MP3 is fetched from: the Fajr adhans come from
    /// their own table (the online catalog has no Fajr entries), the rest
    /// from the serving API. Only used by an explicit download tap.
    /// </summary>
    public static string AudioUrlFor(string id)
    {
        var fajr = FajrAdhanCatalog.AudioUrl(id);
        return fajr.Length > 0 ? fajr : BaseUrl + "/api/v1/athan/" + id;
    }

    public static bool IsDownloaded(string id) => File.Exists(PathFor(id));

    /// <summary>
    /// Returns the catalog: fresh from the network, or — when offline or
    /// refreshing fails — the previously saved list (fromCache = true).
    /// Throws only when there is nothing at all to show.
    /// </summary>
    public async Task<(IReadOnlyList<AdhanEntry> List, bool FromCache)> LoadAsync(bool forceRefresh)
    {
        Directory.CreateDirectory(Dir);

        if (!forceRefresh && File.Exists(CachePath))
        {
            try
            {
                var cached = AdhanCatalog.Parse(await File.ReadAllTextAsync(CachePath));
                if (cached.Count > 0)
                    return (cached, false);
            }
            catch
            {
                // Corrupt cache: fall through to the network.
            }
        }

        try
        {
            var json = await Http.GetStringAsync(BaseUrl + "/api/v1/athan/list");
            var list = AdhanCatalog.Parse(json);
            if (list.Count > 0)
                await File.WriteAllTextAsync(CachePath, json);
            return (list, false);
        }
        catch
        {
            if (File.Exists(CachePath))
            {
                try
                {
                    var cached = AdhanCatalog.Parse(await File.ReadAllTextAsync(CachePath));
                    if (cached.Count > 0)
                        return (cached, true);
                }
                catch
                {
                    // Fall through to the error below.
                }
            }

            throw new IOException("catalog unavailable");
        }
    }

    /// <summary>
    /// Streams one adhan to disk, verifies it really is audio (MP3 frame sync or
    /// ID3 tag — an HTML error page must never end up selected as a sound), then
    /// atomically replaces the previous file.
    /// </summary>
    public async Task DownloadAsync(AdhanEntry entry, IProgress<double>? progress = null)
    {
        Directory.CreateDirectory(Dir);
        var target = PathFor(entry.Id);
        var temp = target + ".tmp";

        try
        {
            using var response = await Http.GetAsync(
                AudioUrlFor(entry.Id), HttpCompletionOption.ResponseHeadersRead);
            response.EnsureSuccessStatusCode();

            var total = response.Content.Headers.ContentLength ?? -1;
            await using (var input = await response.Content.ReadAsStreamAsync())
            await using (var output = File.Create(temp))
            {
                var buffer = new byte[81920];
                long sent = 0;
                int read;
                while ((read = await input.ReadAsync(buffer.AsMemory(0, buffer.Length))) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, read));
                    sent += read;
                    if (total > 0)
                        progress?.Report(Math.Min(1.0, (double)sent / total));
                }

                if (sent < 10_000)
                    throw new InvalidDataException("file too small to be an adhan");
            }

            if (!LooksLikeAudio(temp))
                throw new InvalidDataException("not an MP3");

            File.Move(temp, target, overwrite: true);
            progress?.Report(1.0);
        }
        finally
        {
            try
            {
                if (File.Exists(temp))
                    File.Delete(temp);
            }
            catch
            {
                // A leftover .tmp is harmless.
            }
        }
    }

    public static void Delete(string id)
    {
        try
        {
            File.Delete(PathFor(id));
        }
        catch
        {
            // Already gone is fine.
        }
    }

    /// <summary>ID3 tag or MPEG frame sync — the two ways a real MP3 starts.</summary>
    private static bool LooksLikeAudio(string path)
    {
        using var file = File.OpenRead(path);
        var head = new byte[3];
        if (file.Read(head, 0, 3) < 3)
            return false;

        if (head[0] == 'I' && head[1] == 'D' && head[2] == '3')
            return true;

        return head[0] == 0xFF && (head[1] & 0xE0) == 0xE0;
    }
}
