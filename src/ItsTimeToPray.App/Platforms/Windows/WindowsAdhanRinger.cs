#if WINDOWS
using System.IO;
using Windows.Media.Core;
using Windows.Media.Playback;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Storage;
using ItsTimeToPray.Core.Models;

namespace ItsTimeToPray.App.Services;

/// <summary>
/// Rings the adhan from inside the app at prayer time.
///
/// Why this exists: on some machines the Windows notification platform
/// delivers the toast on time and draws it, but never opens the recording the
/// toast points at — its &lt;audio&gt; element simply never starts, so the call
/// to prayer is silent with nothing in the log to explain it. Verified on
/// 2026-12-09: the Maghrib toast arrived at 16:57:40 (notification database
/// proves it) and the audio log recorded no stream at all, while the very
/// same machine plays a MediaPlayer stream happily — a 4 s probe of a real
/// adhan file was opened and rendered at 17:38:28 that afternoon.
///
/// So the toast keeps its job — a visual confirmation, silent — and the *app*
/// plays the recording itself, read straight off disk through
/// Windows.Media.Playback.MediaPlayer, the same player the catalogue preview
/// uses. It never goes through the notification platform, so whatever is
/// wrong with ms-appx cannot touch it.
///
/// The list it arms is the very list handed to the toast platform, so both
/// fire from one source of truth and one reschedule keeps them in step.
/// </summary>
internal static class WindowsAdhanRinger
{
    /// <summary>
    /// Seconds after a prayer moment within which it may still ring. A tick
    /// can arrive late (a busy machine, a system that just woke), and
    /// HomePage re-arms on the exact second of the prayer — but a device that
    /// was simply off must not blast an adhan hours after the fact, so
    /// anything older than this window is dropped instead of rung.
    /// </summary>
    private const double GraceSeconds = 30;

    private sealed record Due(DateTime FireAt, int Id, Prayer Prayer, bool Friday);

    private static readonly object Gate = new();

    /// <summary>Prayer ids already rung, kept for a couple of days so a re-arm can never ring one twice.</summary>
    private static readonly Dictionary<int, DateTime> Rung = new();

    private static List<Due> _due = new();
    private static IDispatcherTimer? _timer;
    private static MediaPlayer? _player;

    /// <summary>
    /// Arms every prayer moment the notification platform was just handed.
    /// Called on every reschedule (app start, every settings change, and the
    /// second a prayer arrives), so the two always agree on what is coming.
    /// </summary>
    public static void Arm(IReadOnlyList<ScheduledNotification> notifications)
    {
        lock (Gate)
        {
            if (!Settings.AdhanEnabled || !Settings.NotificationsEnabled)
            {
                _due.Clear();
                StopLocked();
                return;
            }

            var now = DateTime.Now;
            var grace = TimeSpan.FromSeconds(GraceSeconds);
            var map = new Dictionary<int, Due>();

            // Armed a moment ago and still inside the grace window: keep it.
            // HomePage re-arms on the exact second a prayer arrives, and the
            // incoming list drops nothing that is late — dropping the
            // just-due prayer here would silence the very adhan this class
            // exists to ring, one tick before it could play.
            foreach (var d in _due)
                if (now - d.FireAt <= grace && !Rung.ContainsKey(d.Id))
                    map[d.Id] = d;

            foreach (var n in notifications)
            {
                // Same test the toast platform uses: a sound at the prayer
                // moment itself, never a lead-time reminder, never a prayer
                // the user switched off.
                if (!n.Sound || !n.IsPrayerMoment || Rung.ContainsKey(n.Id))
                    continue;

                if (n.FireAt > now || now - n.FireAt <= grace)
                    map[n.Id] = new Due(n.FireAt, n.Id, n.Prayer, n.Friday);
            }

            _due = map.Values.OrderBy(d => d.FireAt).ToList();
            PruneRung();
            StartTimerLocked();

            // One line per reschedule so "no adhan rang" can always be told
            // apart from "the ringer was never armed".
            if (_due.Count > 0)
                DeliveryLog.Write(
                    $"adhan ringer: armed {_due.Count} prayer(s), " +
                    $"next {_due[0].FireAt:yyyy-MM-dd HH:mm:ss}");
        }
    }

    /// <summary>Forgets every armed prayer and silences a ringing adhan.</summary>
    public static void Reset()
    {
        lock (Gate)
        {
            _due.Clear();
            StopLocked();
        }
    }

    /// <summary>Silences the ringing adhan — what the stop shortcut calls.</summary>
    public static void Stop()
    {
        lock (Gate)
            StopLocked();
    }

    /// <summary>
    /// Rings the adhan the settings currently point at, right now: the
    /// notification button's test uses it, so pressing it exercises the exact
    /// path a real prayer will take instead of the toast's audio, which is
    /// not the path that sounds on this machine.
    /// </summary>
    public static void PlayNow()
    {
        var path = ResolveFile(Settings.CustomAdhanFile);
        if (path is null)
        {
            DeliveryLog.Write("adhan ringer: no adhan file to play");
            return;
        }

        Play(path, "test");
    }

    // --- Timer --------------------------------------------------------------

    private static void StartTimerLocked()
    {
        if (_timer is not null)
            return;

        _timer = Application.Current?.Dispatcher.CreateTimer();
        if (_timer is null)
            return;

        _timer.Interval = TimeSpan.FromSeconds(1);
        _timer.Tick += OnTick;
        _timer.Start();
    }

    private static void OnTick(object? sender, EventArgs e)
    {
        List<Due>? due = null;

        lock (Gate)
        {
            if (_due.Count == 0)
                return;

            var now = DateTime.Now;
            var grace = TimeSpan.FromSeconds(GraceSeconds);
            var keep = new List<Due>();
            due = new List<Due>();

            foreach (var d in _due)
            {
                if (now < d.FireAt)
                {
                    keep.Add(d);
                    continue;
                }

                if (now - d.FireAt > grace)
                    continue; // slept through it: too late to be an adhan

                due.Add(d);
            }

            _due = keep;
        }

        foreach (var d in due)
        {
            lock (Gate)
                Rung[d.Id] = DateTime.Now; // marked before playing: a re-arm in flight cannot ring it again

            Ring(d.Prayer, d.Friday);
        }
    }

    private static void Ring(Prayer prayer, bool friday)
    {
        var slot = Settings.SlotFor(prayer, friday);
        var path = ResolveFile(Settings.AdhanFileFor(slot));

        if (path is null)
        {
            DeliveryLog.Write($"adhan ringer: no file for slot {slot}");
            return;
        }

        Play(path, slot);
    }

    // --- Playback -----------------------------------------------------------

    private static void Play(string path, string id)
    {
        lock (Gate)
        {
            StopLocked();

            try
            {
                var player = new MediaPlayer();
                player.Source = MediaSource.CreateFromUri(new Uri(path));
                player.MediaEnded += (_, _) => ReleaseFromCallback();
                player.MediaFailed += (_, args) =>
                {
                    DeliveryLog.Write($"adhan ringer: playback failed {args.Error} {args.ErrorMessage}");
                    ReleaseFromCallback();
                };

                _player = player;
                player.Play();
                DeliveryLog.Write($"adhan ringer: ringing {id} from {Path.GetFileName(path)}");
            }
            catch (Exception ex)
            {
                _player = null;
                DeliveryLog.Write($"adhan ringer: cannot start {ex.Message}");
            }
        }
    }

    /// <summary>
    /// Media callbacks arrive on a media thread; the stop itself is
    /// thread-safe under the gate, and the release goes to the UI thread so
    /// disposing never races a tick.
    /// </summary>
    private static void ReleaseFromCallback() =>
        MainThread.BeginInvokeOnMainThread(Stop);

    private static void StopLocked()
    {
        var player = _player;
        _player = null;

        try
        {
            // MediaPlayer has no Stop(): pause first, then dispose — closing
            // the player is what releases the file handle, so the next adhan
            // (or a delete in the catalogue) can open the file again.
            player?.Pause();
            player?.Dispose();
        }
        catch
        {
            // An already-released player is fine.
        }
    }

    // --- File resolution ----------------------------------------------------

    /// <summary>
    /// The recording a prayer sounds with, resolved the way the settings
    /// promise it: the slot's own recording (Friday's Dhuhr, the dawn adhan),
    /// else the general adhan, else the one bundled with the app.
    ///
    /// The toast could only address files inside the package (ms-appx), which
    /// is why the downloaded copy in AppData was never an option for it; this
    /// player runs as the app itself and reads AppData directly, so the choice
    /// the user actually made is the one that plays.
    /// </summary>
    private static string? ResolveFile(string name)
    {
        if (!string.IsNullOrEmpty(name))
        {
            // Downloaded by the catalogue, into the app-private folder.
            var local = Path.Combine(FileSystem.AppDataDirectory, "adhans", name);
            if (File.Exists(local))
                return local;

            // Shipped inside the app.
            var packaged = Path.Combine(AppContext.BaseDirectory, "adhans", name);
            if (File.Exists(packaged))
                return packaged;

            // Stored as a full path by an older version.
            if (File.Exists(name))
                return name;
        }

        var bundled = Path.Combine(AppContext.BaseDirectory, "adhan.mp3");
        return File.Exists(bundled) ? bundled : null;
    }

    /// <summary>Drops rung markers older than two days so the set stays bounded.</summary>
    private static void PruneRung()
    {
        var cutoff = DateTime.Now.AddDays(-2);
        foreach (var stale in Rung.Where(kv => kv.Value < cutoff).Select(kv => kv.Key).ToList())
            Rung.Remove(stale);
    }
}
#endif
