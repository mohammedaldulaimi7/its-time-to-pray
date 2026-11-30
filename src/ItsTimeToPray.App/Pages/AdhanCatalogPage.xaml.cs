using System.ComponentModel;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using ItsTimeToPray.App.Resources.Languages;
using ItsTimeToPray.App.Services;
using ItsTimeToPray.Core.Adhans;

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

    public bool Downloaded { get; set; }

    public bool Busy { get; set; }

    public double Progress { get; set; }

    public bool InUse =>
        Settings.CustomAdhanFile.Length > 0 && Settings.CustomAdhanFile == FileName;

    public string Title
    {
        get
        {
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

            if (Localizer.IsArabic)
            {
                muezzin = AdhanNamesAr.TryGet(Entry.Id, out _, out var arMuezzin) ? arMuezzin : muezzin;
                location = AdhanNamesAr.Location(location);
            }

            if (muezzin.Length == 0 || muezzin == Title)
                return location;
            return location.Length == 0 ? muezzin : $"{muezzin} — {location}";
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
        : InUse ? Localizer.Get("AdhanInUse")
        : Localizer.Get("AdhanUse");

    public bool ActionEnabled => !Busy && !InUse;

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

    public AdhanCatalogPage(INotificationService notifications, PrayerScheduleService schedule)
    {
        InitializeComponent();
        _notifications = notifications;
        _schedule = schedule;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_rows.Count == 0)
            await LoadAsync(forceRefresh: false);
    }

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
            _rows.Clear();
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

    private void OnUseBundledClicked(object? sender, EventArgs e)
    {
        if (Settings.CustomAdhanFile.Length == 0)
            return;

        AdhanSound.Unpublish(Settings.CustomAdhanUri);
        Settings.CustomAdhanFile = string.Empty;
        Settings.CustomAdhanUri = string.Empty;
        Settings.CustomAdhanName = string.Empty;
        RefreshRows();
        Reschedule();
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

    private void UseRow(AdhanRow row)
    {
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

    private void OnRowDeleteClicked(object? sender, EventArgs e)
    {
        if (sender is not BindableObject { BindingContext: AdhanRow row })
            return;

        if (row.InUse)
        {
            AdhanSound.Unpublish(Settings.CustomAdhanUri);
            Settings.CustomAdhanFile = string.Empty;
            Settings.CustomAdhanUri = string.Empty;
            Settings.CustomAdhanName = string.Empty;
        }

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
