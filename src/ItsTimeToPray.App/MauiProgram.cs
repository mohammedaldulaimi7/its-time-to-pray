using Microsoft.Extensions.Logging;
using ItsTimeToPray.App.Services;

namespace ItsTimeToPray.App;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
#if WINDOWS
        // Before anything is built: a second copy would ring a second adhan at
        // prayer time, so it hands the request to the running one and leaves.
        // Fails open inside — an environment that refuses the mutex is not a
        // second copy, and blocking the app from starting over it would be
        // far worse than a possible duplicate.
        if (!WindowsSingleInstance.TryBecomePrimary())
        {
            WindowsSingleInstance.SignalExisting();
            Environment.Exit(0);
        }
#endif

        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();

        builder.ConfigureFonts(fonts =>
        {
            fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
            fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
        });

        builder.Services.AddSingleton<PrayerScheduleService>();
        builder.Services.AddSingleton<INotificationService, NotificationService>();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}
