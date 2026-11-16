using Microsoft.Maui.Controls;
using ItsTimeToPray.App.Resources.Languages;
using ItsTimeToPray.App.Services;
using ItsTimeToPray.Core.Cities;
using ItsTimeToPray.Core.Models;

namespace ItsTimeToPray.App.Pages;

/// <summary>One row of the city list, ready for data binding.</summary>
public sealed record CityOption(City City, string Display);

/// <summary>One row of the country list (level 1 of the two-level picker).</summary>
public sealed record CountryOption(CountryInfo Country, string Display);

public partial class CityPickerPage : ContentPage
{
    private readonly CityRepository _cities = new();
    private string _query = string.Empty;
    private CountryInfo? _selectedCountry;

    public CityPickerPage()
    {
        InitializeComponent();
        ShowResults();
    }

    private string Language => Localizer.IsArabic ? "ar" : "en";

    private void ShowResults()
    {
        if (_query.Trim().Length > 0)
        {
            // Search always spans every country, whatever level we are on.
            ShowLevel(null);
            CitiesList.ItemsSource = _cities.Search(_query, Language)
                .Select(c => new CityOption(c, c.DisplayName(Language)))
                .ToList();
            return;
        }

        if (_selectedCountry is null)
        {
            // Level 1: the countries, sorted alphabetically.
            ShowLevel(null);
            CitiesList.ItemsSource = _cities.Countries(Language)
                .Select(c => new CountryOption(c, $"{c.Name} ({c.CityCount})"))
                .ToList();
            return;
        }

        // Level 2: the cities of the chosen country.
        ShowLevel(_selectedCountry);
        CitiesList.ItemsSource = _cities.CitiesOfCountry(_selectedCountry.Key, Language)
            .Select(c => new CityOption(c, c.LocalizedName(Language)))
            .ToList();
    }

    /// <summary>Shows or hides the level-2 chrome (back button + country header).</summary>
    private void ShowLevel(CountryInfo? country)
    {
        var level2 = country is not null;
        BackButton.IsVisible = level2;
        CountryHeader.IsVisible = level2;
        CountryHeader.Text = level2 ? $"{country!.Name} ({country.CityCount})" : string.Empty;
    }

    private void OnSearchChanged(object? sender, TextChangedEventArgs e)
    {
        _query = e.NewTextValue ?? string.Empty;
        ShowResults();
    }

    private async void OnRowTapped(object? sender, TappedEventArgs e)
    {
        switch ((sender as BindableObject)?.BindingContext)
        {
            case CountryOption country:
                _selectedCountry = country.Country;
                ShowResults();
                // TalkBack: land on the back button so the new level and the
                // way out are announced right away.
                MainThread.BeginInvokeOnMainThread(() => BackButton.Focus());
                break;

            case CityOption option:
                Settings.CityId = option.City.Id;
                Settings.UseGps = false;
                await Shell.Current.GoToAsync("..");
                break;
        }
    }

    private void OnBackClicked(object? sender, EventArgs e) => GoToCountries();

    private void GoToCountries()
    {
        _selectedCountry = null;
        ShowResults();
        MainThread.BeginInvokeOnMainThread(() => CitiesList.Focus());
    }

    /// <summary>
    /// Android back button: first leaves the search, then goes up from the
    /// city list to the country list, and only then leaves the page.
    /// </summary>
    protected override bool OnBackButtonPressed()
    {
        if (_query.Trim().Length > 0)
        {
            SearchBox.Text = string.Empty; // TextChanged re-renders the list
            return true;
        }

        if (_selectedCountry is not null)
        {
            GoToCountries();
            return true;
        }

        return base.OnBackButtonPressed();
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
