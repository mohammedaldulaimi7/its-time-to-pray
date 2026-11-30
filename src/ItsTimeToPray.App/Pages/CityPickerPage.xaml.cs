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
    private bool _lastLimit;

    public CityPickerPage()
    {
        InitializeComponent();
        ShowResults();
    }

    private string Language => Localizer.IsArabic ? "ar" : "en";

    /// <summary>Never bind more rows than this: keeps TalkBack scrolling fast and rules out OOM.</summary>
    private const int MaxRows = 500;

    private void ShowResults()
    {
        if (_selectedCountry is null)
        {
            // Level 1: the countries (filtered by the query), alphabetically.
            ShowLevel(null);
            var countries = _cities.Countries(Language, _query);
            CitiesList.ItemsSource = countries
                .Take(MaxRows)
                .Select(c => new CountryOption(c, $"{c.Name} ({c.CityCount})"))
                .ToList();
            ShowLimit(countries.Count);
            return;
        }

        // Level 2: the cities of the chosen country, narrowed by the query.
        ShowLevel(_selectedCountry);
        var cities = _cities.CitiesOfCountry(_selectedCountry.Key, Language, _query);
        CitiesList.ItemsSource = cities
            .Take(MaxRows)
            .Select(c => new CityOption(c, c.LocalizedName(Language)))
            .ToList();
        ShowLimit(cities.Count);
    }

    /// <summary>Tells the user when a list was cut short (and how to see the rest).</summary>
    private void ShowLimit(int total)
    {
        if (total > MaxRows)
        {
            StatusLabel.Text = Localizer.FormatGendered(
                "ListLimited", Settings.Gender, MaxRows, total);
            StatusLabel.IsVisible = true;
        }
        else if (StatusLabel.IsVisible && _lastLimit)
        {
            StatusLabel.IsVisible = false;
        }

        _lastLimit = total > MaxRows;
    }

    /// <summary>Shows or hides the level-2 chrome (back button + country header).</summary>
    private void ShowLevel(CountryInfo? country)
    {
        var level2 = country is not null;
        BackButton.IsVisible = level2;
        CountryHeader.IsVisible = level2;
        CountryHeader.Text = level2 ? $"{country!.Name} ({country.CityCount})" : string.Empty;

        // The search box always describes the list it filters right now.
        var hint = Localizer.GetGendered(
            level2 ? "SearchCityHint" : "SearchCountryHint", Settings.Gender);
        SearchBox.Placeholder = hint;
        SemanticProperties.SetDescription(SearchBox, hint);
    }

    private void OnSearchChanged(object? sender, TextChangedEventArgs e)
    {
        _query = e.NewTextValue ?? string.Empty;
        ShowResults();
    }

    // EventArgs (not TappedEventArgs): the row is a Button now, and the same
    // handler would still fit a TapGestureRecognizer (contravariance).
    private async void OnRowTapped(object? sender, EventArgs e)
    {
        switch ((sender as BindableObject)?.BindingContext)
        {
            case CountryOption country:
                _selectedCountry = country.Country;
                ClearSearch(); // the query matched countries, not their cities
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
        ClearSearch();
        ShowResults();
        MainThread.BeginInvokeOnMainThread(() => CitiesList.Focus());
    }

    /// <summary>Empties the search box (and re-renders the current level).</summary>
    private void ClearSearch()
    {
        _query = string.Empty;
        if (SearchBox.Text?.Length > 0)
            SearchBox.Text = string.Empty; // TextChanged re-renders the list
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
