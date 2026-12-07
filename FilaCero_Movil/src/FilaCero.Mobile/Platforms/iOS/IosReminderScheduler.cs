#if IOS
using Foundation;
using UserNotifications;

namespace FilaCero.Mobile.Notifications;

/// <summary>Notificaciones locales iOS: el sistema las entrega aunque la app no esté abierta.</summary>
public sealed class IosReminderScheduler : INotificationScheduler
{
    private const string Prefix = "filacero-cita-";
    private static UNUserNotificationCenter Center => UNUserNotificationCenter.Current;

    public async Task<bool> HasPermissionAsync()
    {
        var settings = await Center.GetNotificationSettingsAsync();
        return settings.AuthorizationStatus == UNAuthorizationStatus.Authorized ||
               settings.AuthorizationStatus == UNAuthorizationStatus.Provisional;
    }

    public Task<bool> RequestPermissionAsync()
    {
        var tcs = new TaskCompletionSource<bool>();
        Center.RequestAuthorization(UNAuthorizationOptions.Alert | UNAuthorizationOptions.Sound,
            (granted, error) =>
            {
                if (error is null) tcs.TrySetResult(granted);
                else tcs.TrySetException(new InvalidOperationException(error.LocalizedDescription));
            });
        return tcs.Task;
    }

    public async Task ReplaceAsync(IReadOnlyCollection<AppointmentReminder> upcoming)
    {
        // Se reemplazan únicamente solicitudes identificadas con el prefijo de FilaCero.
        var existing = await Center.GetPendingNotificationRequestsAsync();
        var oldIds = existing.Select(x => x.Identifier)
            .Where(id => id.StartsWith(Prefix, StringComparison.Ordinal)).ToArray();
        if (oldIds.Length > 0) Center.RemovePendingNotificationRequests(oldIds);
        foreach (var next in upcoming.OrderBy(x => x.WhenUtc).Take(64))
        {
            var utc = next.WhenUtc.UtcDateTime;
            var calendar = new NSDateComponents
            {
                TimeZone = NSTimeZone.FromName("UTC"),
                Year = utc.Year, Month = utc.Month, Day = utc.Day,
                Hour = utc.Hour, Minute = utc.Minute, Second = utc.Second
            };
            var content = new UNMutableNotificationContent
            {
                Title = "FilaCero · Recordatorio de cita",
                Body = next.Body,
                Sound = UNNotificationSound.Default
            };
            var request = UNNotificationRequest.FromIdentifier(Prefix + next.Id,
                content, UNCalendarNotificationTrigger.CreateTrigger(calendar, false));
            var tcs = new TaskCompletionSource<bool>();
            Center.AddNotificationRequest(request, error =>
            {
                if (error is null) tcs.TrySetResult(true);
                else tcs.TrySetException(new InvalidOperationException(error.LocalizedDescription));
            });
            await tcs.Task;
        }
    }

    public Task CancelAllAsync()
    {
        // No cancela alertas de otras apps; todas las notificaciones son de este proyecto.
        Center.RemoveAllPendingNotificationRequests();
        return Task.CompletedTask;
    }
}
#endif
