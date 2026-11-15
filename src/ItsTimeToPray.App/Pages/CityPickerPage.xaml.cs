using Microsoft.Maui.Controls;
using ItsTimeToPray.App.Resources.Languages;
using ItsTimeToPray.App.Services;
using ItsTimeToPray.Core.Cities;
using ItsTimeToPray.Core.Models;

namespace ItsTimeToPray.App.Pages;

/// <summary>One row of the city list, ready for data binding.</summary>
public sealed record CityOption(City City, string Display);

public partial class CityPickerPage : ContentPage
{
    private readonly CityRepository _cities = new();
    private string _query = string.Empty;

    public CityPickerPage()
    {
        InitializeComponent();
        ShowResults();
    }

    private string Language => Localizer.IsArabic ? "ar" : "en";

    private void ShowResults()
    {
        var results = _cities.Search(_query, Language);
        CitiesList.ItemsSource = results
            .Select(c => new CityOption(c, c.DisplayName(Language)))
            .ToList();
    }

    private void OnSearchChanged(object? sender, TextChangedEventArgs e)
    {
        _query = e.NewTextValue ?? string.Empty;
        ShowResults();
    }

    private async void OnCityTapped(object? sender, TappedEventArgs e)
    {
        if ((sender as BindableObject)?.BindingContext is not CityOption option)
            return;

        Settings.CityId = option.City.Id;
        Settings.UseGps = false;
        await Shell.Current.GoToAsync("..");
    }

    private async void OnGpsClicked(object? sender, EventArgs e)
    {
        GpsButton.IsEnabled = false;
        try
        {
            var result = await GpsService.AcquireAsync();
            if (result == GpsService.Result.Success)
            {
                await Shell.Current.GoToAsync("..");
                return;
            }

            StatusLabel.Text = Localizer.Get(
                result == GpsService.Result.Denied ? "LocationDenied" : "LocationFailed");
            StatusLabel.IsVisible = true;
        }
        finally
        {
            GpsButton.IsEnabled = true;
        }
    }
}
