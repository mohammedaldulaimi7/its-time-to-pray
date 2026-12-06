using System.ComponentModel;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using ItsTimeToPray.App.Resources.Languages;
using ItsTimeToPray.App.Services;
using ItsTimeToPray.Core.Adhans;
using ItsTimeToPray.Core.Models;

namespace ItsTimeToPray.App.Pages;

/// <summary>One catalog row, notifying the UI when its state changes.</summary>
public sealed class AdhanRow : INotifyPropertyChanged
{
    public AdhanRow(AdhanEntry entry)
    {
        Entry = entry;
        Downloaded = AdhanCatalogService.IsDownloaded(entry.Id);
    }

    public AdhanEntry Entry { get; }

    public string FileName => AdhanCatalogService.FileName(Entry.Id);

    /// <summary>
    /// True for the Fajr adhans of the fixed table: they are labeled and
    /// activated apart from the ordinary catalog (the dawn call is the one
    /// that carries "الصلاة خير من النوم").
    /// </summary>
    public bool IsFajr => FajrAdhanCatalog.IsFajr(Entry.Id);

    public bool Downloaded { get; set; }

    public bool Busy { get; set; }

    public double Progress { get; set; }

    public bool InUse => IsFajr
        ? Settings.FajrAdhanFile.Length > 0 && Settings.FajrAdhanFile == FileName
        : Settings.CustomAdhanFile.Length > 0 && Settings.CustomAdhanFile == FileName;

    /// <summary>A listen-preview download is fetching the clip right now.</summary>
    public bool Previewing { get; set; }

    /// <summary>
    /// How far the preview has come (0–1). A silent spinner reads as "stuck";
    /// a percentage that moves tells the line is alive, which matters because
    /// these clips stream over the network.
    /// </summary>
    public double PreviewProgress { get; set; }

    /// <summary>True while this row's clip is sounding.</summary>
    public bool IsListening => AdhanPreview.IsPlaying(Entry.Id);

    /// <summary>Listen button label: the offer, the fetching state, or the stop.</summary>
    public string ListenText => Previewing
        ? PreviewProgress > 0
            ? Localizer.Format(
                "AdhanListeningPct", (int)Math.Round(PreviewProgress * 100))
            : Localizer.Get("AdhanListening")
        : IsListening ? Localizer.Get("AdhanStop")
        : Localizer.Get("AdhanListen");

    /// <summary>
    /// The listen button is the one control that must stay live while its own
    /// preview is fetching — tapping again cancels it — but never alongside a
    /// real download, which owns the row's progress line.
    /// </summary>
    public bool ListenEnabled => !Busy;

    /// <summary>Button name: the listen action plus which adhan it applies to.</summary>
    public string ListenDesc => $"{ListenText} {Title}";

    public string Title
    {
        get
        {
            if (IsFajr)
                return FajrAdhanCatalog.TryGet(Entry.Id, out var fajr)
                    ? fajr.Name(Localizer.IsArabic)
                    : Entry.Name;

            if (Localizer.IsArabic && AdhanNamesAr.TryGet(Entry.Id, out var name, out _))
                return name;
            return string.IsNullOrWhiteSpace(Entry.Name) ? Entry.Muezzin : Entry.Name;
        }
    }

    public string Sub
    {
        get
        {
            var muezzin = Entry.Muezzin ?? string.Empty;
            var location = Entry.Location ?? string.Empty;
            string text;

            if (IsFajr)
            {
                // The name on the row is the muezzin himself; the line under
                // it says what he is doing here: "أذان الفجر — مكة المكرمة".
                location = FajrAdhanCatalog.TryGet(Entry.Id, out var fajr)
                    ? fajr.Location(Localizer.IsArabic)
                    : location;
                var label = Localizer.Get("AdhanFajrLabel");
                text = location.Length == 0 ? label : $"{label} — {location}";
            }
            else
            {
                if (Localizer.IsArabic)
                {
                    muezzin = AdhanNamesAr.TryGet(Entry.Id, out _, out var arMuezzin) ? arMuezzin : muezzin;
                    location = AdhanNamesAr.Location(location);
                }

                text = muezzin.Length == 0 || muezzin == Title
                    ? location
                    : location.Length == 0 ? muezzin : $"{muezzin} — {location}";
            }

            // The downloaded state stays visible on the row itself: hearing
            // a clip is one thing, knowing the file sits on the device is
            // another — and screen readers speak it aloud with the row.
            return Downloaded
                ? $"{text} · {Localizer.Get("AdhanOnDevice")}"
                : text;
        }
    }

    /// <summary>
    /// Accessible name of the row itself: on Windows the CollectionView item
    /// container otherwise announces its internal wrapper type
    /// ("Microsoft.Maui.Controls.Platform.ItemTemplateContext"), which is
    /// useless — screen-reader users navigate this list by names.
    /// </summary>
    public string RowDesc => Sub.Length > 0 ? $"{Title} — {Sub}" : Title;

    /// <summary>Button name: the action plus which adhan it applies to.</summary>
    public string ActionDesc => $"{ActionText} {Title}";

    /// <summary>Same for the delete button (its Text is the same on every row).</summary>
    public string DeleteDesc => $"{Localizer.Get("AdhanDelete")} {Title}";

    public string ActionText => Busy
        ? Localizer.Format("AdhanDownloading", (int)Math.Round(Progress * 100))
        : !Downloaded ? Localizer.Get("AdhanDownload")
        : InUse ? Localizer.Get(IsFajr ? "AdhanFajrInUse" : "AdhanInUse")
        : Localizer.Get(IsFajr ? "AdhanFajrUse" : "AdhanUse");

    public bool ActionEnabled => !Busy && !InUse && !Previewing;

    public bool DeleteVisible => Downloaded && !Busy;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Re-reads the settings-dependent state and notifies the bindings.</summary>
    public void Refresh() => RaiseAll();

    public void RaiseAll()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Title)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Sub)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RowDesc)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ActionText)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ActionDesc)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ActionEnabled)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DeleteVisible)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DeleteDesc)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ListenText)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ListenEnabled)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ListenDesc)));
    }
}

/// <summary>
/// Catalog of downloadable adhans: list, per-row download / use / delete,
/// plus a revert-to-bundled button. Network only on explicit user actions.
/// </summary>
public partial class AdhanCatalogPage : ContentPage
{
    private readonly AdhanCatalogService _service = new();
    private readonly INotificationService _notifications;
    private readonly PrayerScheduleService _schedule;
    private readonly List<AdhanRow> _rows = [];
    private bool _loading;

    /// <summary>
    /// The fetch behind the row currently preparing a listen-preview. One at a
    /// time: tapping the row again, or leaving the page, cancels it.
    /// </summary>
    private CancellationTokenSource? _previewCts;

    public AdhanCatalogPage(INotificationService notifications, PrayerScheduleService schedule)
    {
        InitializeComponent();
        _notifications = notifications;
        _schedule = schedule;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        // A clip may have ended (or been stopped elsewhere) while this page
        // was covered: re-read every row so the buttons tell the truth.
        AdhanPreview.StateChanged += OnPreviewStateChanged;
        RefreshRows();

        if (_rows.Count == 0)
            await LoadAsync(forceRefresh: false);
    }

    protected override void OnDisappearing()
    {
        AdhanPreview.StateChanged -= OnPreviewStateChanged;

        // Sound belongs to this screen: leaving it cancels a fetch in flight
        // and silences anything still playing.
        _previewCts?.Cancel();
        AdhanPreview.Stop();
        RefreshRows();

        base.OnDisappearing();
    }

    private void OnPreviewStateChanged() => RefreshRows();

    private async Task LoadAsync(bool forceRefresh)
    {
        if (_loading)
            return;

        _loading = true;
        RefreshButton.IsEnabled = false;
        ShowStatus(Localizer.Get("AdhanLoading"));

        try
        {
            var (list, fromCache) = await _service.LoadAsync(forceRefresh);
            _rows.Clear();
            AddFajrRows();
            foreach (var entry in list)
                _rows.Add(new AdhanRow(entry));
            List.ItemsSource = _rows;

            if (fromCache)
                ShowStatus(Localizer.Get("AdhanCatalogOffline"));
            else
                HideStatus();
        }
        catch
        {
            // The online list is gone — the Fajr muezzins still are not:
            // they ship with the app, so the section the user opens this
            // page for (the dawn adhan) stays reachable while offline.
            _rows.Clear();
            AddFajrRows();
            List.ItemsSource = _rows;
            ShowStatus(Localizer.Get("AdhanCatalogError"));
        }
        finally
        {
            RefreshButton.IsEnabled = true;
            _loading = false;
        }
    }

    private async void OnRefreshClicked(object? sender, EventArgs e) =>
        await LoadAsync(forceRefresh: true);

    /// <summary>
    /// The Fajr muezzins, always first in the list: the dawn adhan is what
    /// the user opens this page to find, and its rows must not depend on
    /// the network — this table lives in the app.
    /// </summary>
    private void AddFajrRows()
    {
        foreach (var fajr in FajrAdhanCatalog.All)
            _rows.Add(new AdhanRow(
                new AdhanEntry(fajr.Id, fajr.NameEn, fajr.NameEn, fajr.LocationEn)));
    }

    private void OnUseBundledClicked(object? sender, EventArgs e)
    {
        if (Settings.CustomAdhanFile.Length == 0 &&
            !Settings.AdhanSlots.Any(slot => Settings.GetAdhanFile(slot).Length > 0))
            return;

        AdhanSound.Unpublish(Settings.CustomAdhanUri);
        Settings.CustomAdhanFile = string.Empty;
        Settings.CustomAdhanUri = string.Empty;
        Settings.CustomAdhanName = string.Empty;

        // Reverting means "the bundled adhan for everything" — the default
        // for every slot, each of which may now carry a recording of its
        // own (Friday's included), or a choice made for one would have no
        // way back.
        foreach (var slot in Settings.AdhanSlots)
        {
            AdhanSound.Unpublish(Settings.GetAdhanUri(slot));
            Settings.SetAdhanFile(slot, string.Empty);
            Settings.SetAdhanUri(slot, string.Empty);
            Settings.SetAdhanName(slot, string.Empty);
        }

        RefreshRows();
        Reschedule();
    }

    /// <summary>
    /// Lets every slot that points at this recording go of it — the general
    /// adhan and each of the six slots (the five prayers + Friday) — before
    /// the file is deleted. Clearing only the slot the row happens to
    /// display would leave the others naming a file that no longer exists.
    /// </summary>
    private static void ClearSlotsUsing(string file)
    {
        if (Settings.CustomAdhanFile == file)
        {
            AdhanSound.Unpublish(Settings.CustomAdhanUri);
            Settings.CustomAdhanFile = string.Empty;
            Settings.CustomAdhanUri = string.Empty;
            Settings.CustomAdhanName = string.Empty;
        }

        foreach (var slot in Settings.AdhanSlots)
        {
            if (Settings.GetAdhanFile(slot) != file)
                continue;

            AdhanSound.Unpublish(Settings.GetAdhanUri(slot));
            Settings.SetAdhanFile(slot, string.Empty);
            Settings.SetAdhanUri(slot, string.Empty);
            Settings.SetAdhanName(slot, string.Empty);
        }
    }

    private async void OnRowActionClicked(object? sender, EventArgs e)
    {
        if (sender is not BindableObject { BindingContext: AdhanRow row })
            return;

        if (row.Downloaded)
        {
            if (!row.InUse)
                UseRow(row);
            return;
        }

        await DownloadRowAsync(row);
    }

    private async Task DownloadRowAsync(AdhanRow row)
    {
        row.Busy = true;
        row.Progress = 0;
        row.RaiseAll();

        // Screen readers never speak button-text changes (NVDA confirmed), so
        // announce start / throttled progress / outcome explicitly. A download
        // can finish in ~1.5 s with 14 UI updates — announcing each one would
        // flood speech; speak milestones (every 25 %) at most every 800 ms.
        var lastBucket = 0; // the start announcement already covers 0–24 %
        var lastAnnouncedAt = 0L;
        SemanticScreenReader.Announce(Localizer.Format("AdhanAnnounceStart", row.Title));

        try
        {
            var progress = new Progress<double>(value =>
            {
                row.Progress = value;
                row.RaiseAll();

                var pct = (int)Math.Round(value * 100);
                var bucket = pct / 25;
                var now = Environment.TickCount64;
                if (pct > 0 && pct < 100 && bucket > lastBucket && now - lastAnnouncedAt >= 800)
                {
                    lastBucket = bucket;
                    lastAnnouncedAt = now;
                    SemanticScreenReader.Announce(
                        Localizer.Format("AdhanAnnounceProgress", row.Title, pct));
                }
            });
            await _service.DownloadAsync(row.Entry, progress);
            row.Downloaded = true;
            HideStatus();
            SemanticScreenReader.Announce(Localizer.Format("AdhanAnnounceDone", row.Title));
        }
        catch
        {
            ShowStatus(Localizer.GetGendered("AdhanDownloadError", Settings.Gender));
            SemanticScreenReader.Announce(Localizer.Format("AdhanAnnounceFailed", row.Title));
        }
        finally
        {
            row.Busy = false;
            row.RaiseAll();
        }
    }

    /// <summary>
    /// "Hear him before you keep him": plays the row's clip without making it
    /// the adhan. The file already on the device plays at once (the real
    /// download, a clip heard before, or the copy the Windows build ships);
    /// otherwise a taste is fetched into the preview cache first. Tapping the
    /// row that is sounding stops it, and tapping the one preparing cancels
    /// its fetch — one control, three honest states.
    /// </summary>
    private async void OnRowListenClicked(object? sender, EventArgs e)
    {
        if (sender is not BindableObject { BindingContext: AdhanRow row })
            return;

        if (row.IsListening)
        {
            AdhanPreview.Stop();
            return;
        }

        if (row.Previewing)
        {
            _previewCts?.Cancel();
            return;
        }

        await ListenAsync(row);
    }

    private async Task ListenAsync(AdhanRow row)
    {
        var id = row.Entry.Id;

        // Already on the device: no network, no waiting, no state to track.
        if (AdhanCatalogService.LocalListenPathFor(id) is { } local &&
            AdhanPreview.Play(id, local))
        {
            SemanticScreenReader.Announce(Localizer.Format("AdhanAnnounceListen", row.Title));
            return;
        }

        _previewCts?.Cancel();
        _previewCts = new CancellationTokenSource();
        var token = _previewCts.Token;

        row.Previewing = true;
        row.PreviewProgress = 0;
        row.RaiseAll();
        SemanticScreenReader.Announce(Localizer.Format("AdhanAnnounceListenStart", row.Title));

        try
        {
            // A percent that keeps moving is what tells a slow line apart from
            // a dead one — the exact doubt this feature ran into on device.
            var progress = new Progress<double>(value =>
            {
                row.PreviewProgress = value;
                row.RaiseAll();
            });

            await _service.DownloadPreviewAsync(row.Entry, progress, token);
            token.ThrowIfCancellationRequested();

            if (AdhanPreview.Play(id, AdhanCatalogService.PreviewPathFor(id)))
                SemanticScreenReader.Announce(Localizer.Format("AdhanAnnounceListen", row.Title));
            else
                ShowStatus(Localizer.GetGendered("AdhanListenError", Settings.Gender));
        }
        catch (OperationCanceledException)
        {
            // The user tapped again or left the page: silence is the answer.
        }
        catch (TimeoutException)
        {
            // Out of patience, not out of choice: the line went quiet. Say why,
            // or the row just snaps back to "listen" and the user never knows.
            ShowStatus(Localizer.GetGendered("AdhanListenSlow", Settings.Gender));
            SemanticScreenReader.Announce(Localizer.Format("AdhanAnnounceFailed", row.Title));
        }
        catch
        {
            ShowStatus(Localizer.GetGendered("AdhanListenError", Settings.Gender));
            SemanticScreenReader.Announce(Localizer.Format("AdhanAnnounceFailed", row.Title));
        }
        finally
        {
            row.Previewing = false;
            row.PreviewProgress = 0;
            row.RaiseAll();
        }
    }

    private void UseRow(AdhanRow row)
    {
        if (row.IsFajr)
        {
            UseFajrRow(row);
            return;
        }

        // Publish first: if the platform refuses, the previous adhan stays active.
        var uri = AdhanSound.Publish(AdhanCatalogService.PathFor(row.Entry.Id));
        if (uri is null)
        {
            ShowStatus(Localizer.Get("AdhanUseError"));
            return;
        }

        if (Settings.CustomAdhanUri.Length > 0 && Settings.CustomAdhanUri != uri)
            AdhanSound.Unpublish(Settings.CustomAdhanUri);

        Settings.CustomAdhanFile = row.FileName;
        Settings.CustomAdhanUri = uri;
        Settings.CustomAdhanName = string.IsNullOrWhiteSpace(row.Entry.Muezzin)
            ? row.Entry.Name
            : row.Entry.Muezzin;
        Settings.AdhanEnabled = true; // choosing a sound means wanting to hear it

        RefreshRows();
        Reschedule();
        HideStatus();
    }

    /// <summary>
    /// The Fajr slot, filled on its own: the dawn adhan is chosen apart
    /// from the others so the five daytime prayers keep the adhan they
    /// already had (the behaviour before 1.0.0.30 was one adhan for all).
    /// </summary>
    private void UseFajrRow(AdhanRow row)
    {
        var uri = AdhanSound.Publish(AdhanCatalogService.PathFor(row.Entry.Id));
        if (uri is null)
        {
            ShowStatus(Localizer.Get("AdhanUseError"));
            return;
        }

        if (Settings.FajrAdhanUri.Length > 0 && Settings.FajrAdhanUri != uri)
            AdhanSound.Unpublish(Settings.FajrAdhanUri);

        Settings.FajrAdhanFile = row.FileName;
        Settings.FajrAdhanUri = uri;
        Settings.FajrAdhanName = string.IsNullOrWhiteSpace(row.Entry.Muezzin)
            ? row.Entry.Name
            : row.Entry.Muezzin;
        Settings.AdhanEnabled = true;

        RefreshRows();
        Reschedule();
        HideStatus();
    }

    private void OnRowDeleteClicked(object? sender, EventArgs e)
    {
        if (sender is not BindableObject { BindingContext: AdhanRow row })
            return;

        // Every slot pointing at this recording lets go of it, not only the
        // one this row happens to display: a file chosen for Dhuhr would
        // otherwise outlive its own deletion.
        ClearSlotsUsing(row.FileName);

        AdhanCatalogService.Delete(row.Entry.Id);
        row.Downloaded = false;
        RefreshRows();
        Reschedule();
    }

    private void RefreshRows()
    {
        foreach (var row in _rows)
            row.Refresh();
    }

    private void Reschedule()
    {
        try
        {
            var snapshot = _schedule.Snapshot();
            _notifications.RescheduleAll(_schedule.BuildNotifications(snapshot));
        }
        catch
        {
            // Notification bookkeeping must never break the catalog UI.
        }
    }

    private void ShowStatus(string text)
    {
        StatusLabel.Text = text;
        StatusLabel.IsVisible = true;
    }

    private void HideStatus()
    {
        StatusLabel.IsVisible = false;
    }
}
