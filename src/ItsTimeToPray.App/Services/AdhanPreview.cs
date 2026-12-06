using Microsoft.Maui.ApplicationModel;

namespace ItsTimeToPray.App.Services;

/// <summary>
/// Plays an adhan file for a quick listen in the catalog: the user hears
/// the muezzin before deciding to keep him (listen first, download
/// second). One clip at a time, never touched by the notification
/// pipeline. MAUI ships no player, so each platform keeps its own
/// behind the #if blocks.
/// </summary>
public static class AdhanPreview
{
#if WINDOWS
    private static Windows.Media.Playback.MediaPlayer? _player;
#elif ANDROID
    private static Android.Media.MediaPlayer? _player;
#endif

    /// <summary>Id of the clip currently sounding, or null.</summary>
    public static string? PlayingId { get; private set; }

    /// <summary>Raised when playback starts or stops (any thread).</summary>
    public static event Action? StateChanged;

    public static bool IsPlaying(string id) => PlayingId == id;

    /// <summary>
    /// Starts <paramref name="filePath"/> as the preview of <paramref name="id"/>
    /// (stopping any previous one first). False = the file is gone or the
    /// platform refused; nothing then sounds.
    /// </summary>
    public static bool Play(string id, string filePath)
    {
        Stop();

        if (!File.Exists(filePath))
            return false;

#if WINDOWS
        try
        {
            var player = new Windows.Media.Playback.MediaPlayer();
            player.Source = Windows.Media.Core.MediaSource.CreateFromUri(new Uri(filePath));
            player.MediaEnded += (_, _) => StopFromCallback();
            player.MediaFailed += (_, _) => StopFromCallback();
            _player = player;
            player.Play();
        }
        catch
        {
            _player = null;
            return false;
        }
#elif ANDROID
        try
        {
            var player = new Android.Media.MediaPlayer();
            player.SetDataSource(filePath);
            // Async prepare: the callback arrives on this (UI) thread's
            // looper, so Start/Completion need no marshalling.
            player.Prepared += (_, _) =>
            {
                try
                {
                    player.Start();
                }
                catch
                {
                    StopFromCallback();
                }
            };
            player.Completion += (_, _) => StopFromCallback();
            player.Error += (_, _) => StopFromCallback();
            _player = player;
            player.PrepareAsync();
        }
        catch
        {
            _player = null;
            return false;
        }
#else
        return false;
#endif

        PlayingId = id;
        RaiseStateChanged();
        return true;
    }

    /// <summary>Stops the preview if one is sounding (safe to call always).</summary>
    public static void Stop()
    {
#if WINDOWS
        var player = _player;
        _player = null;
        try
        {
            // Windows.Media.Playback.MediaPlayer has no Stop(): pause it,
            // then dispose — closing the player is what releases the clip's
            // file handle, so the next preview (or a delete) can open it.
            player?.Pause();
            player?.Dispose();
        }
        catch
        {
            // An already-released player is fine.
        }
#elif ANDROID
        var player = _player;
        _player = null;
        try
        {
            player?.Stop();
            player?.Dispose();
        }
        catch
        {
            // An already-released player is fine.
        }
#endif

        var wasPlaying = PlayingId != null;
        PlayingId = null;
        if (wasPlaying)
            RaiseStateChanged();
    }

    /// <summary>
    /// Platform callbacks (media ended / failed) may arrive on any thread;
    /// the stop itself is thread-safe, the notification goes to the UI.
    /// </summary>
    private static void StopFromCallback() =>
        MainThread.BeginInvokeOnMainThread(Stop);

    private static void RaiseStateChanged() =>
        MainThread.BeginInvokeOnMainThread(() => StateChanged?.Invoke());
}
