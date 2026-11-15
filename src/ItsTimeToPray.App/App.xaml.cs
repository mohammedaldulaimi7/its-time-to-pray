using ItsTimeToPray.App.Resources.Languages;
using ItsTimeToPray.App.Services;

namespace ItsTimeToPray.App;

public partial class App : Application
{
    public App()
    {
        InitializeComponent();

        Localizer.CultureChanged += OnCultureChanged;

        // Apply the saved language preference before anything is rendered.
        Localizer.ApplyLanguage(Settings.Language);
    }

    protected override Window CreateWindow(IActivationState? activationState) =>
        new(new AppShell()) { Title = Localizer.Get("AppTitle") };

    private void OnCultureChanged(object? sender, EventArgs e)
    {
        // Rebuild the shell so every translated string and the layout
        // direction are re-evaluated with the new culture. Runs after the
        // current event finishes to avoid tearing a page down mid-event.
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (Windows.Count > 0)
            {
                Windows[0].Page = new AppShell();
                Windows[0].Title = Localizer.Get("AppTitle");
            }
        });
    }
}
