using ItsTimeToPray.App.Pages;
using ItsTimeToPray.App.Resources.Languages;

namespace ItsTimeToPray.App;

public partial class AppShell : Shell
{
    public AppShell()
    {
        InitializeComponent();

        // Layout direction follows the active language.
        FlowDirection = Localizer.IsArabic
            ? FlowDirection.RightToLeft
            : FlowDirection.LeftToRight;

        Routing.RegisterRoute("settings", typeof(SettingsPage));
        Routing.RegisterRoute("settingssection", typeof(SettingsSectionPage));
        Routing.RegisterRoute("citypicker", typeof(CityPickerPage));
        Routing.RegisterRoute("adhancatalog", typeof(AdhanCatalogPage));
        Routing.RegisterRoute("setup", typeof(SetupPage));
    }
}
