using System.Text.Json;
using System.Text.Json.Serialization;
using ItsTimeToPray.App.Resources.Languages;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Storage;

namespace ItsTimeToPray.App.Services;

/// <summary>
/// Checks the published site for a newer Android build and — with the user's
/// agreement — downloads the APK and hands it to the system installer.
///
/// The check runs at most once a day, never blocks the UI and does nothing
/// until <see cref="SiteBase"/> points at the real site: prayer-time
/// calculation must stay fully offline.
/// </summary>
public static class UpdateService
{
    /// <summary>
    /// Root of the update site, without a trailing slash. While it still
    /// carries the placeholder the whole service stays inert — a guess here
    /// must never send the app to a dead host.
    /// </summary>
    private const string SiteBase = "https://mohammedaldulaimi7.github.io";

    /// <summary>A launch is not a reason to hit the server; a day is.</summary>
    private static readonly TimeSpan CheckInterval = TimeSpan.FromDays(1);

    /// <summary>Long enough for a few MB on a slow line; the stream itself is what matters.</summary>
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(5) };

    /// <summary>
    /// The same silent-line rule as the adhan catalog: every read restarts
    /// this clock, so a link that crawls but moves may take as long as it
    /// needs while one that stops moving fails in seconds.
    /// </summary>
    private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(20);

    /// <summary>One check at a time — OnAppearing can fire again mid-fetch.</summary>
    private static bool _busy;

    private static bool IsConfigured =>
        !SiteBase.Contains("YOUR-SITE", StringComparison.Ordinal);

    /// <summary>The shape of update.json as published next to the site.</summary>
    private sealed class UpdateManifest
    {
        [JsonPropertyName("versionCode")]
        public long VersionCode { get; set; }

        [JsonPropertyName("versionName")]
        public string VersionName { get; set; } = string.Empty;

        [JsonPropertyName("apkUrl")]
        public string ApkUrl { get; set; } = string.Empty;

        /// <summary>
        /// Where Windows finds its own package. May be absolute (GitHub
        /// Releases lives on another host) or a bare name on the site.
        /// </summary>
        [JsonPropertyName("msixUrl")]
        public string MsixUrl { get; set; } = string.Empty;

        [JsonPropertyName("mandatory")]
        public bool Mandatory { get; set; }

        [JsonPropertyName("notes")]
        public Dictionary<string, string>? Notes { get; set; }
    }

    /// <summary>
    /// Launch hook: Android only, at most once a day, failures swallowed —
    /// an update problem must never disturb prayer times.
    /// </summary>
    public static async Task CheckOnLaunchAsync()
    {
        try
        {
            if (!IsConfigured || DeviceInfo.Platform != DevicePlatform.Android)
                return;

            if (_busy)
                return;

            var now = DateTime.UtcNow.Ticks;
            if (Settings.LastUpdateCheckTicks > 0 &&
                now - Settings.LastUpdateCheckTicks < CheckInterval.Ticks)
                return;

            _busy = true;
            try
            {
                await CheckCoreAsync();
            }
            finally
            {
                _busy = false;
            }
        }
        catch
        {
            // Network, parse or UI failure. The timestamp is only written
            // after a successful fetch, so the next launch simply retries.
        }
    }

    /// <summary>
    /// Fetches update.json and stamps the daily clock. The stamp is written
    /// whatever the answer says, so a dismissed prompt returns tomorrow
    /// instead of at the very next launch.
    /// </summary>
    private static async Task<UpdateManifest?> FetchManifestAsync()
    {
        var json = await Http.GetStringAsync(SiteBase.TrimEnd('/') + "/update.json");
        var manifest = JsonSerializer.Deserialize<UpdateManifest>(json);

        Settings.LastUpdateCheckTicks = DateTime.UtcNow.Ticks;
        return manifest;
    }

    /// <summary>Asks the user and, on a yes, downloads and installs.</summary>
    private static async Task OfferAsync(UpdateManifest manifest)
    {
        var shell = Shell.Current;
        if (shell is null)
            return;

        var body = Localizer.Format("UpdateAvailableBody", manifest.VersionName);
        var note = NoteFor(manifest.Notes);
        if (!string.IsNullOrWhiteSpace(note))
            body += "\n\n" + note;

        bool go;
        if (manifest.Mandatory)
        {
            // One button only: the dialog offers no "later", so its
            // completion is the go-ahead.
            await shell.DisplayAlertAsync(
                Localizer.Get("UpdateAvailableTitle"), body, Localizer.Get("UpdateNow"));
            go = true;
        }
        else
        {
            go = await shell.DisplayAlertAsync(
                Localizer.Get("UpdateAvailableTitle"), body,
                Localizer.Get("UpdateNow"), Localizer.Get("UpdateLater"));
        }

        if (go)
            await DownloadAndInstallAsync(manifest);
    }

    private static async Task CheckCoreAsync()
    {
        var manifest = await FetchManifestAsync();
        if (manifest is null || manifest.VersionCode <= CurrentVersionCode())
            return;

        await OfferAsync(manifest);
    }

    /// <summary>Release notes in the active language, falling back to the other one.</summary>
    private static string? NoteFor(Dictionary<string, string>? notes)
    {
        if (notes is null || notes.Count == 0)
            return null;

        var preferred = Localizer.IsArabic ? "ar" : "en";
        var other = preferred == "ar" ? "en" : "ar";

        if (notes.TryGetValue(preferred, out var primary) &&
            !string.IsNullOrWhiteSpace(primary))
            return primary.Trim();

        if (notes.TryGetValue(other, out var fallback) &&
            !string.IsNullOrWhiteSpace(fallback))
            return fallback.Trim();

        return null;
    }

    /// <summary>
    /// Downloads the APK behind a progress page, then hands it to the system
    /// installer. A failed attempt clears the daily stamp so the next launch
    /// offers the download again instead of waiting a full day.
    /// </summary>
    private static async Task DownloadAndInstallAsync(UpdateManifest manifest)
    {
        var shell = Shell.Current;
        if (shell is null)
            return;

        var directory = Path.Combine(FileSystem.CacheDirectory, "updates");
        Directory.CreateDirectory(directory);

#if WINDOWS
        var target = Path.Combine(directory, "update.msix");
        var url = ResolveMsixUrl(manifest.MsixUrl);
#else
        var target = Path.Combine(directory, "app.apk");
        var url = ResolveApkUrl(manifest.ApkUrl);
#endif

        var bar = new ProgressBar { Progress = 0 };
        var modal = new ContentPage
        {
            Title = Localizer.Get("UpdateDownloading"),
            BackgroundColor = (Color)Application.Current!.Resources["PageBackground"],
            Content = new VerticalStackLayout
            {
                Spacing = 20,
                VerticalOptions = LayoutOptions.Center,
                Children =
                {
                    new Label
                    {
                        Text = Localizer.Get("UpdateDownloading"),
                        HorizontalOptions = LayoutOptions.Center,
                        TextColor = (Color)Application.Current!.Resources["TextPrimary"]
                    },
                    bar
                }
            }
        };

        var pushed = false;
        try
        {
            await shell.Navigation.PushModalAsync(modal);
            pushed = true;

            await DownloadAsync(
                url, target,
                new Progress<double>(progress => bar.Progress = progress),
                CancellationToken.None);
        }
        catch
        {
            await PopQuietAsync(shell, pushed);
            Settings.LastUpdateCheckTicks = 0;
            await shell.DisplayAlertAsync(
                Localizer.Get("AppTitle"),
                Localizer.Get("UpdateFailed"),
                Localizer.Get("UpdateOk"));
            return;
        }

        await PopQuietAsync(shell, pushed);

        try
        {
#if WINDOWS
            LaunchMsix(target);
#else
            InstallApk(target);
#endif
        }
        catch
        {
            Settings.LastUpdateCheckTicks = 0;
            await shell.DisplayAlertAsync(
                Localizer.Get("AppTitle"),
                Localizer.Get("UpdateInstallFailed"),
                Localizer.Get("UpdateOk"));
        }
    }

    /// <summary>
    /// Removes the progress page when it is still up — the user may have
    /// dismissed it with the back button already, and popping an empty
    /// stack throws.
    /// </summary>
    private static async Task PopQuietAsync(Shell shell, bool pushed)
    {
        if (!pushed)
            return;

        try
        {
            await shell.Navigation.PopModalAsync();
        }
        catch
        {
            // Already gone.
        }
    }

    private static Uri ResolveApkUrl(string apkUrl) =>
        new(new Uri(SiteBase.TrimEnd('/') + "/"), apkUrl);

    /// <summary>
    /// msixUrl may be absolute — GitHub Releases lives on another host —
    /// or a bare file name sitting on the site itself. An empty value
    /// degrades to the site root, which is not a zip, so the download
    /// guard rejects it before anything can be installed.
    /// </summary>
    private static Uri ResolveMsixUrl(string msixUrl) =>
        msixUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? new Uri(msixUrl)
            : new Uri(new Uri(SiteBase.TrimEnd('/') + "/"), msixUrl);

    /// <summary>
    /// Streams the APK to disk, verifies it really is a zip (an HTML error
    /// page must never reach the installer), then atomically replaces the
    /// previous download.
    /// </summary>
    private static async Task DownloadAsync(
        Uri url, string target, IProgress<double>? progress, CancellationToken token)
    {
        var temp = target + ".tmp";

        try
        {
            using var response = await Http.GetAsync(
                url, HttpCompletionOption.ResponseHeadersRead, token);
            response.EnsureSuccessStatusCode();

            var total = response.Content.Headers.ContentLength ?? -1;
            await using (var input = await response.Content.ReadAsStreamAsync(token))
            await using (var output = File.Create(temp))
            {
                // One clock per read, restarted by every byte that arrives:
                // it bounds silence, not transfer time.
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
                    throw new InvalidDataException("file too small to be an APK");
            }

            token.ThrowIfCancellationRequested();

            if (!LooksLikeZip(temp))
                throw new InvalidDataException("not a zip");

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

    /// <summary>The first two bytes of every zip/APK: "PK".</summary>
    private static bool LooksLikeZip(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            Span<byte> head = stackalloc byte[2];
            return stream.Read(head) == 2 && head[0] == (byte)'P' && head[1] == (byte)'K';
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// versionCode of the installed build — the gate for "is anything newer".
    /// Android calls the number versionCode; Windows keeps the very same
    /// number in the revision of its package version (1.0.0.42), so one
    /// comparison answers for both platforms.
    /// </summary>
    private static long CurrentVersionCode()
    {
#if ANDROID
        var context = Android.App.Application.Context;
        var info = context.PackageManager!.GetPackageInfo(
            context.PackageName!, (Android.Content.PM.PackageInfoFlags)0)!;

        // getLongVersionCode() exists only on API 28+; below that the int
        // holds the whole value.
        if (OperatingSystem.IsAndroidVersionAtLeast(28))
            return info.LongVersionCode;

#pragma warning disable CS0618 // versionCode: the only option below API 28
        return info.VersionCode;
#pragma warning restore CS0618
#elif WINDOWS
        return Windows.ApplicationModel.Package.Current.Id.Version.Revision;
#else
        return 0;
#endif
    }

    /// <summary>
    /// The installed version in the site's own words — 1.0.43 — so the
    /// settings page can show a number the user can hold against a release.
    /// Android reports the display version ("1.0") and Windows the whole
    /// package version ("1.0.0.43"), so the first two parts are taken and
    /// the revision appended: doing it blindly would print 1.0.0.43.43.
    /// </summary>
    public static string CurrentVersionLabel()
    {
        var code = CurrentVersionCode();
        var parts = AppInfo.Current.VersionString.Split('.');
        var head = parts.Length >= 2 ? $"{parts[0]}.{parts[1]}" : AppInfo.Current.VersionString;
        return $"{head}.{code}";
    }

    /// <summary>What a manual check found, so the page can say it in words.</summary>
    public enum UpdateCheckOutcome
    {
        /// <summary>The site is not configured yet — there is nothing to ask.</summary>
        NotConfigured,

        /// <summary>Another check is still in flight.</summary>
        Busy,

        /// <summary>The installed build is the newest one published.</summary>
        UpToDate,

        /// <summary>A newer build exists; the offer dialog has been shown.</summary>
        UpdateAvailable,

        /// <summary>No answer — offline, or the site did not reply.</summary>
        Failed,
    }

    /// <summary>
    /// The check the user asks for: no daily gate, both platforms, and a
    /// spoken answer either way. The launch hook keeps its own throttle —
    /// a deliberate tap is the one thing allowed to spend the request at
    /// once, which is the whole point of having a button.
    /// </summary>
    public static async Task<UpdateCheckOutcome> CheckNowAsync()
    {
        if (!IsConfigured)
            return UpdateCheckOutcome.NotConfigured;

        if (_busy)
            return UpdateCheckOutcome.Busy;

        _busy = true;
        try
        {
            var manifest = await FetchManifestAsync();
            if (manifest is null)
                return UpdateCheckOutcome.Failed;

            if (manifest.VersionCode <= CurrentVersionCode())
                return UpdateCheckOutcome.UpToDate;

            await OfferAsync(manifest);
            return UpdateCheckOutcome.UpdateAvailable;
        }
        catch
        {
            // Offline, TLS, a hostile proxy, an HTML error page: all of them
            // are "could not check", never "no update".
            return UpdateCheckOutcome.Failed;
        }
        finally
        {
            _busy = false;
        }
    }

#if ANDROID
    /// <summary>The authority declared for our FileProvider in AndroidManifest.xml.</summary>
    private const string ApkAuthority = "com.itstimetopray.app.update.fileprovider";
#endif

    /// <summary>
    /// Hands the downloaded APK to the system installer through our own
    /// FileProvider — file:// URIs are refused for installs since API 24.
    /// </summary>
    private static void InstallApk(string apkPath)
    {
#if ANDROID
        var context = Android.App.Application.Context;
        var uri = AndroidX.Core.Content.FileProvider.GetUriForFile(
            context, ApkAuthority, new Java.IO.File(apkPath));

        var intent = new Android.Content.Intent(Android.Content.Intent.ActionView);
        intent.SetDataAndType(uri, "application/vnd.android.package-archive");
        intent.AddFlags(
            Android.Content.ActivityFlags.GrantReadUriPermission |
            Android.Content.ActivityFlags.NewTask);
        context.StartActivity(intent);
#endif
    }

#if WINDOWS
    /// <summary>
    /// Hands the downloaded package to App Installer, which shows the real
    /// consent dialog and does the registering — the same path a double
    /// click in Explorer takes, so nothing has to run elevated.
    /// </summary>
    private static void LaunchMsix(string path) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path)
        {
            UseShellExecute = true,
        });
#endif
}
