using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls;
using ItsTimeToPray.Core.Models;

namespace ItsTimeToPray.App.Pages;

public enum HomeRowKind
{
    Dates,
    Dhikr,
    NextPrayer,
    Section,
    Time,
    Occasion,
}

/// <summary>
/// One row of the home page list. The page updates these properties
/// instead of named labels so every row becomes a real list item:
/// NVDA reads rows with the down/up arrows (same behaviour as the city
/// list) and TalkBack swipes through them.
/// </summary>
public sealed class HomeRow : INotifyPropertyChanged
{
    private string _gregorian = string.Empty;
    private string _hijri = string.Empty;
    private string _nextCaption = string.Empty;
    private string _nextName = string.Empty;
    private string _countdownText = "--:--:--";
    private string _currentLine = string.Empty;
    private bool _currentLineVisible;
    private string _sectionText = string.Empty;
    private string _title = string.Empty;
    private string _infoTitle = string.Empty;
    private string _infoBody = string.Empty;
    private string _timeText = string.Empty;
    private string _badgeText = string.Empty;
    private bool _badgeVisible;
    private bool _isActive;
    private FontAttributes _timeAttributes = FontAttributes.Bold;
    private Color _titleColor = Colors.Black;
    private Color _timeColor = Colors.Black;

    public HomeRow(HomeRowKind kind, Prayer? prayer = null)
    {
        Kind = kind;
        Prayer = prayer;
    }

    public HomeRowKind Kind { get; }

    public Prayer? Prayer { get; }

    // --- Dates card ---
    public string Gregorian { get => _gregorian; set => Set(ref _gregorian, value); }
    public string Hijri { get => _hijri; set => Set(ref _hijri, value); }

    // --- Next-prayer card ---
    public string NextCaption { get => _nextCaption; set => Set(ref _nextCaption, value); }
    public string NextName { get => _nextName; set => Set(ref _nextName, value); }
    public string CountdownText { get => _countdownText; set => Set(ref _countdownText, value); }
    public string CurrentLine { get => _currentLine; set => Set(ref _currentLine, value); }
    public bool CurrentLineVisible { get => _currentLineVisible; set => Set(ref _currentLineVisible, value); }

    // --- Section title ---
    public string SectionText { get => _sectionText; set => Set(ref _sectionText, value); }

    // --- Info card (dhikr + counters/occasions) ---
    public string InfoTitle { get => _infoTitle; set => Set(ref _infoTitle, value); }
    public string InfoBody { get => _infoBody; set => Set(ref _infoBody, value); }

    // --- Prayer-time rows ---
    public string Title { get => _title; set => Set(ref _title, value); }
    public string TimeText { get => _timeText; set => Set(ref _timeText, value); }
    public string BadgeText { get => _badgeText; set => Set(ref _badgeText, value); }
    public bool BadgeVisible { get => _badgeVisible; set => Set(ref _badgeVisible, value); }
    public bool IsActive { get => _isActive; set => Set(ref _isActive, value); }
    public FontAttributes TimeAttributes { get => _timeAttributes; set => Set(ref _timeAttributes, value); }
    public Color TitleColor { get => _titleColor; set => Set(ref _titleColor, value); }
    public Color TimeColor { get => _timeColor; set => Set(ref _timeColor, value); }

    /// <summary>
    /// Full spoken text of the row. WinUI list items take their accessible
    /// name from SemanticProperties.Description, so this must contain
    /// everything a screen-reader user needs to hear for the row.
    /// </summary>
    public string SemanticText => Kind switch
    {
        HomeRowKind.Dates => $"{Gregorian} — {Hijri}",
        HomeRowKind.Dhikr => $"{InfoTitle} {InfoBody}",
        HomeRowKind.NextPrayer when CurrentLineVisible =>
            $"{NextCaption} {NextName} {CountdownText} {CurrentLine}",
        HomeRowKind.NextPrayer => $"{NextCaption} {NextName} {CountdownText}",
        HomeRowKind.Section => SectionText,
        HomeRowKind.Occasion => $"{InfoTitle} {InfoBody}",
        _ => BadgeVisible ? $"{Title} {BadgeText} {TimeText}" : $"{Title} {TimeText}",
    };

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return;

        var oldSemantic = SemanticText;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

        // Only raise the computed name when it really changed, so screen
        // readers never see a name-change event carrying identical text.
        if (!string.Equals(oldSemantic, SemanticText, StringComparison.Ordinal))
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SemanticText)));
    }
}

/// <summary>
/// Picks the visual template for each home row kind (dates card, dhikr /
/// counters info card, green next-prayer card, section title,
/// prayer-time row).
/// </summary>
public sealed class HomeRowTemplateSelector : DataTemplateSelector
{
    public DataTemplate? DatesTemplate { get; set; }
    public DataTemplate? InfoTemplate { get; set; }
    public DataTemplate? NextPrayerTemplate { get; set; }
    public DataTemplate? SectionTemplate { get; set; }
    public DataTemplate? TimeRowTemplate { get; set; }

    protected override DataTemplate? OnSelectTemplate(object item, BindableObject container) =>
        item is HomeRow row
            ? row.Kind switch
            {
                HomeRowKind.Dates => DatesTemplate,
                HomeRowKind.Dhikr => InfoTemplate,
                HomeRowKind.Occasion => InfoTemplate,
                HomeRowKind.NextPrayer => NextPrayerTemplate,
                HomeRowKind.Section => SectionTemplate,
                _ => TimeRowTemplate,
            }
            : null;
}

/// <summary>
/// Switches a prayer-time row between the normal card style and the
/// highlighted (next/current) style.
/// </summary>
public sealed class IsActiveToStyleConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Application.Current!.Resources[value is true ? "TimeRowActive" : "TimeRow"];

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
