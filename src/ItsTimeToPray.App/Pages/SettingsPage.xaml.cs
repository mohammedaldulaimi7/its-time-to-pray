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
}
