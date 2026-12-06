using Microsoft.Maui.Storage;
using ItsTimeToPray.App.Resources.Languages;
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

    /// <summary>
    /// The connection is dead when it goes silent for this long.
    ///
    /// <see cref="HttpClient.Timeout"/> only guards the moment the headers arrive —
    /// once <see cref="HttpCompletionOption.ResponseHeadersRead"/> hands back
    /// the body, nothing bounds it. A link that dies at 31 % of an MP3 there
    /// would hang the caller for ever, which is exactly what happened on the
    /// phone: a <c>.tmp</c> frozen at 917 KB for an hour, with the button still
    /// reading "preparing". So every read restarts this clock: a line that
    /// crawls but moves may take as long as it needs, and one that stops moving
    /// fails in seconds.
    /// </summary>
    private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(20);

    /// <summary>
    /// A taste is judged quickly. The real download keeps the long timeout (a
    /// few MB on a poor line is legitimate); a preview that has not arrived
    /// within this budget is not a taste any more, it is a wait, and the row
    /// says so instead of offering "preparing" for ever.
    /// </summary>
    private static readonly TimeSpan PreviewBudget = TimeSpan.FromSeconds(45);

    /// <summary>
    /// Partial files orphaned by a process that died mid-transfer — the
    /// <c>finally</c> that would delete them never ran. Only old ones: a live
    /// transfer writes to its <c>.tmp</c> constantly, and a silent one is
    /// stopped by <see cref="StallTimeout"/> and cleaned by its own handler.
    /// </summary>
    private static void SweepStaleTemps()
    {
        var cutoff = DateTime.UtcNow.AddMinutes(-5);

        foreach (var dir in new[] { Dir, PreviewDir })
        {
            try
            {
                if (!Directory.Exists(dir))
                    continue;

                foreach (var temp in Directory.GetFiles(dir, "*.tmp"))
                {
                    if (File.GetLastWriteTimeUtc(temp) >= cutoff)
                        continue;

                    try
                    {
                        File.Delete(temp);
                    }
                    catch
                    {
                        // Unreachable file: the next attempt truncates it anyway.
                    }
                }
            }
            catch
            {
                // Sweeping is hygiene; it must never block a download.
            }
        }
    }

    private static string Dir => Path.Combine(FileSystem.AppDataDirectory, "adhans");

    private static string CachePath => Path.Combine(Dir, "catalog.json");

    /// <summary>
    /// A taste, not a collection: where listen-before-download clips are
    /// cached. Kept apart from <see cref="Dir"/> so a preview can never be
    /// mistaken for a real download, and trimmed to the newest few so
    /// browsing the whole catalog cannot fill the disk.
    /// </summary>
    private static string PreviewDir => Path.Combine(FileSystem.AppDataDirectory, "previews");

    /// <summary>File name of an adhan inside <see cref="Dir"/> (stable, derived from the id).</summary>
    public static string FileName(string id) => id + ".mp3";

    /// <summary>Absolute path of a downloaded adhan (may not exist yet).</summary>
    public static string PathFor(string id) => Path.Combine(Dir, FileName(id));

    /// <summary>Absolute path of a cached listen-preview (may not exist yet).</summary>
    public static string PreviewPathFor(string id) => Path.Combine(PreviewDir, FileName(id));

    // --- What a downloaded file is called -----------------------------------

    /// <summary>Saved catalog by id, re-read only when the cache file changes.</summary>
    private static Dictionary<string, AdhanEntry>? _saved;

    private static DateTime _savedStamp = DateTime.MinValue;

    private static Dictionary<string, AdhanEntry>? SavedById()
    {
        try
        {
            var stamp = File.Exists(CachePath) ? File.GetLastWriteTimeUtc(CachePath) : DateTime.MinValue;
            if (_saved is null || stamp != _savedStamp)
            {
                _savedStamp = stamp;
                _saved = new Dictionary<string, AdhanEntry>();
                if (stamp != DateTime.MinValue)
                    foreach (var entry in AdhanCatalog.Parse(File.ReadAllText(CachePath)))
                        _saved[entry.Id] = entry;
            }

            return _saved;
        }
        catch
        {
            return null; // unreadable cache: the caller falls back to the file name
        }
    }

    /// <summary>
    /// The words a sound file is known by, so a settings row, a picker item
    /// and a notification channel all say the same thing about the same
    /// recording. Offline by construction — the fixed Fajr table, the Arabic
    /// table over the API's Latin text, then the catalog list already saved
    /// on disk; the network is never touched. An id none of those knows
    /// returns "" so each caller may choose its own fallback (a channel
    /// should say "الأذان", a row may show the file name instead).
    /// </summary>
    public static string DisplayName(string file)
    {
        var id = Path.GetFileNameWithoutExtension(file ?? string.Empty);
        if (id.Length == 0)
            return string.Empty;

        if (FajrAdhanCatalog.TryGet(id, out var fajr))
            return fajr.Name(Localizer.IsArabic);

        if (Localizer.IsArabic &&
            AdhanNamesAr.TryGet(id, out var name, out var muezzin) &&
            (muezzin.Length > 0 || name.Length > 0))
            return muezzin.Length > 0 ? muezzin : name;

        if (SavedById() is { } table && table.TryGetValue(id, out var entry))
            return entry.Muezzin.Length > 0 ? entry.Muezzin : entry.Name;

        return string.Empty;
    }

    /// <summary>
    /// Best local file to hear this id right now, or null when none is on the
    /// device yet: the real download first (it is what the user chose to keep),
    /// then a clip heard before, then the copy the Windows build ships inside
    /// its own package — on Windows every row therefore plays with no network
    /// at all, and on Android only the rows already fetched do.
    /// </summary>
    public static string? LocalListenPathFor(string id)
    {
        var downloaded = PathFor(id);
        if (File.Exists(downloaded))
            return downloaded;

        var preview = PreviewPathFor(id);
        if (File.Exists(preview))
            return preview;

        return PackagedPathFor(id);
    }

    /// <summary>
    /// File name inside the Windows package (…\adhans\&lt;id&gt;.mp3), or null —
    /// Android packages only the default adhan, so its rows fall through to
    /// the fetch. Never throws: no package context simply means "not here".
    /// </summary>
    private static string? PackagedPathFor(string id)
    {
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "adhans", FileName(id));
            return File.Exists(path) ? path : null;
        }
        catch
        {
            return null;
        }
    }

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

    public async Task DownloadAsync(AdhanEntry entry, IProgress<double>? progress = null)
    {
        Directory.CreateDirectory(Dir);
        SweepStaleTemps();
        await FetchAsync(entry, PathFor(entry.Id), progress, CancellationToken.None);

        // The kept file supersedes the taste that sold it — one copy per id.
        DeletePreview(entry.Id);
    }

    /// <summary>
    /// Fetches the same file for the listen preview — into the preview cache,
    /// so hearing a muezzin never counts as downloading him. Cancelled by the
    /// row's second tap or by leaving the page; the partial file is discarded.
    /// </summary>
    public async Task DownloadPreviewAsync(
        AdhanEntry entry,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(PreviewDir);
        SweepStaleTemps();

        // Two ways to stop: the user (second tap / leaving the page) or the
        // budget. The page must tell them apart — one is silence by choice,
        // the other is a failure worth saying out loud.
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(PreviewBudget);

        try
        {
            await FetchAsync(entry, PreviewPathFor(entry.Id), progress, budget.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("the preview did not arrive in time");
        }

        TrimPreviews();
    }

    /// <summary>Drops a preview once the real download replaces it.</summary>
    public static void DeletePreview(string id)
    {
        try
        {
            File.Delete(PreviewPathFor(id));
        }
        catch
        {
            // Already gone is fine.
        }
    }

    /// <summary>Keeps only the newest few preview clips on disk.</summary>
    private static void TrimPreviews()
    {
        try
        {
            const int keep = 6;
            var files = Directory.GetFiles(PreviewDir)
                .Select(p => new FileInfo(p))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .ToList();
            for (var i = keep; i < files.Count; i++)
                files[i].Delete();
        }
        catch
        {
            // A preview folder problem must never block a preview.
        }
    }

    /// <summary>
    /// Streams one adhan to disk, verifies it really is audio (MP3 frame sync or
    /// ID3 tag — an HTML error page must never end up selected as a sound), then
    /// atomically replaces the previous file.
    /// </summary>
    private async Task FetchAsync(
        AdhanEntry entry, string target, IProgress<double>? progress, CancellationToken token)
    {
        var temp = target + ".tmp";

        try
        {
            using var response = await Http.GetAsync(
                AudioUrlFor(entry.Id), HttpCompletionOption.ResponseHeadersRead, token);
            response.EnsureSuccessStatusCode();

            var total = response.Content.Headers.ContentLength ?? -1;
            await using (var input = await response.Content.ReadAsStreamAsync(token))
            await using (var output = File.Create(temp))
            {
                // One clock per read, restarted by every byte that arrives: it
                // bounds silence, not transfer time. Cancelling the token is
                // what actually aborts the socket read underneath us.
                using var stall = CancellationTokenSource.CreateLinkedTokenSource(token);

                var buffer = new byte[81920];
                long sent = 0;
                while (true)
                {
                    stall.CancelAfter(StallTimeout);

                    int read;
                    try
                    {
                        read = await input.ReadAsync(
                            buffer.AsMemory(0, buffer.Length), stall.Token);
                    }
                    catch (OperationCanceledException) when (!token.IsCancellationRequested)
                    {
                        // Our clock, not the caller's: the line stopped talking.
                        throw new TimeoutException(
                            $"no data for {StallTimeout.TotalSeconds:0} seconds");
                    }

                    if (read <= 0)
                        break;

                    await output.WriteAsync(buffer.AsMemory(0, read), token);
                    sent += read;
                    if (total > 0)
                        progress?.Report(Math.Min(1.0, (double)sent / total));
                }

                if (sent < 10_000)
                    throw new InvalidDataException("file too small to be an adhan");
            }

            token.ThrowIfCancellationRequested();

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

        // The taste goes with the kept copy: a deleted row must not leave a
        // clip behind that still plays.
        DeletePreview(id);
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
