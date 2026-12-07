using ItsTimeToPray.App.Resources.Languages;
using ItsTimeToPray.App.Services;
using Microsoft.Maui.Controls;

namespace ItsTimeToPray.App.Pages;

public partial class SettingsPage : ContentPage
{
    public SettingsPage() => InitializeComponent();

    // Each menu entry pushes the section page; the query key decides which
    // cards SettingsSectionPage keeps visible and what the title reads.
    private static Task OpenSection(string key) =>
        Shell.Current.GoToAsync($"settingssection?s={key}");

    private async void OnGeneralClicked(object? sender, EventArgs e) =>
        await OpenSection("general");

    private async void OnTimesClicked(object? sender, EventArgs e) =>
        await OpenSection("times");

    private async void OnCityClicked(object? sender, EventArgs e) =>
        await OpenSection("city");

    private async void OnAlertsClicked(object? sender, EventArgs e) =>
        await OpenSection("alerts");

    private async void OnShortcutsClicked(object? sender, EventArgs e) =>
        await OpenSection("shortcuts");

    private async void OnAboutClicked(object? sender, EventArgs e) =>
        await OpenSection("about");

    protected override void OnAppearing()
    {
        base.OnAppearing();

        // Re-read on every appearance: the language may have been changed on
        // another page since this one was last shown.
        var version = Localizer.Format(
            "CurrentVersion", UpdateService.CurrentVersionLabel());

        VersionLabel.Text = version;

        // A screen reader prefers the description over the text, so pointing
        // it at the same formatted sentence is what makes the number audible
        // — the resource on its own still contains the literal "{0}".
        SemanticProperties.SetDescription(VersionLabel, version);

        UpdateStatusLabel.Text = string.Empty;
    }

    /// <summary>
    /// The check the user asks for. Nothing here is throttled — a tap is
    /// the one thing allowed to spend the request at once — and every path
    /// ends in words, because "no update" is a result worth saying out loud
    /// rather than silence the user has to interpret.
    /// </summary>
    private async void OnCheckUpdateClicked(object? sender, EventArgs e)
    {
        CheckUpdateButton.IsEnabled = false;
        UpdateStatusLabel.Text = Localizer.Get("UpdateChecking");

        UpdateService.UpdateCheckOutcome outcome;
        try
        {
            outcome = await UpdateService.CheckNowAsync();
        }
        finally
        {
            CheckUpdateButton.IsEnabled = true;
        }

        var message = outcome switch
        {
            UpdateService.UpdateCheckOutcome.UpToDate =>
                Localizer.GetGendered("UpdateUpToDate", Settings.Gender),
            UpdateService.UpdateCheckOutcome.UpdateAvailable =>
                Localizer.GetGendered("UpdateFound", Settings.Gender),
            _ => Localizer.GetGendered("UpdateCheckFailed", Settings.Gender),
        };

        UpdateStatusLabel.Text = message;

        // An update already spoke for itself through the offer dialog, so
        // only the quiet outcomes need repeating — and a dialog is the one
        // announcement every screen reader on every platform makes.
        if (outcome != UpdateService.UpdateCheckOutcome.UpdateAvailable)
            await Shell.Current.DisplayAlertAsync(
                Localizer.Get("UpdateCheckNow"), message, Localizer.Get("UpdateOk"));
    }
}
