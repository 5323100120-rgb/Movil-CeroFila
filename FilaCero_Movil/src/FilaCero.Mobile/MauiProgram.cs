using FilaCero.Mobile.Pages;
using FilaCero.Mobile.Services;
using FilaCero.Mobile.Notifications;
using Microsoft.Extensions.Logging;

namespace FilaCero.Mobile;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>().ConfigureFonts(_ => { });
#if DEBUG
        builder.Logging.AddDebug();
#endif
#if ANDROID
        builder.Services.AddSingleton<INotificationScheduler, AndroidReminderScheduler>();
#elif IOS
        builder.Services.AddSingleton<INotificationScheduler, IosReminderScheduler>();
#endif
        builder.Services.AddSingleton<AppointmentReminders>();
        builder.Services.AddSingleton<ISessionStorage, MauiSessionStorage>();
        builder.Services.AddSingleton<AppState>();
        builder.Services.AddSingleton<FilaCeroApi>();
        builder.Services.AddSingleton<MainTabsPage>();
        builder.Services.AddSingleton<HomePage>();
        builder.Services.AddSingleton<RegisterPage>();
        builder.Services.AddSingleton<TicketPage>();
        builder.Services.AddSingleton<BookingPage>();
        builder.Services.AddSingleton<TriagePage>();
        builder.Services.AddSingleton<FolioPage>();
        builder.Services.AddSingleton<SettingsPage>();
        return builder.Build();
    }
}
