using Microsoft.Maui.Controls;
using ItsTimeToPray.App.Services;

namespace ItsTimeToPray.App.Resources.Languages;

/// <summary>
/// XAML markup that resolves a localized string at build time:
/// <c>&lt;Label Text="{lang:Translate Fajr}" /&gt;</c>.
/// The gender form is applied too: in Arabic, a saved female profile
/// picks the "&lt;key&gt;_F" variant when the resources provide one.
/// </summary>
[ContentProperty(nameof(Key))]
public class TranslateExtension : IMarkupExtension
{
    public string Key { get; set; } = string.Empty;

    public object ProvideValue(IServiceProvider serviceProvider) =>
        Localizer.GetGendered(Key, Settings.Gender);
}
