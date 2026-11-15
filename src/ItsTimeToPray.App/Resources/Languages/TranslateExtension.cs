using Microsoft.Maui.Controls;

namespace ItsTimeToPray.App.Resources.Languages;

/// <summary>
/// XAML markup that resolves a localized string at build time:
/// <c>&lt;Label Text="{lang:Translate Fajr}" /&gt;</c>
/// </summary>
[ContentProperty(nameof(Key))]
public class TranslateExtension : IMarkupExtension
{
    public string Key { get; set; } = string.Empty;

    public object ProvideValue(IServiceProvider serviceProvider) => Localizer.Get(Key);
}
