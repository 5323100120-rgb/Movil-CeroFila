#if ANDROID
using System.Text.Json;
using Android.App;
using Android.Content;
using Android.OS;
using Microsoft.Maui.ApplicationModel;
using AndroidApp = Android.App.Application;
using Notification = Android.App.Notification;

namespace FilaCero.Mobile.Notifications;

/// <summary>Alarma Android persistente al cerrar la app. Reprogramada al reiniciar el equipo.</summary>
public sealed class AndroidReminderScheduler : INotificationScheduler
{
    internal const string ChannelId = "filacero_recordatorios";
    internal const string IdExtra = "reminder_id";
    internal const string BodyExtra = "reminder_body";
    internal const string StoreName = "filacero_reminders_v1";
    internal const string StoreKey = "reminders";

    internal static Context Context => AndroidApp.Context;

    public Task<bool> HasPermissionAsync() => CheckPermissionAsync();
    private static async Task<bool> CheckPermissionAsync()
    {
        if (Build.VERSION.SdkInt < BuildVersionCodes.Tiramisu) return true;
        return await Permissions.CheckStatusAsync<Permissions.PostNotifications>() == PermissionStatus.Granted;
    }

    public async Task<bool> RequestPermissionAsync()
    {
        if (Build.VERSION.SdkInt < BuildVersionCodes.Tiramisu) return true;
        var status = await MainThread.InvokeOnMainThreadAsync(
            () => Permissions.RequestAsync<Permissions.PostNotifications>());
        return status == PermissionStatus.Granted;
    }

    internal static List<AppointmentReminder> ReadStored()
    {
        try
        {
            var json = Context.GetSharedPreferences(StoreName, FileCreationMode.Private)?.GetString(StoreKey, "[]") ?? "[]";
            return JsonSerializer.Deserialize<List<AppointmentReminder>>(json) ?? [];
        }
        catch (Exception) { return []; }
    }

    internal static void SaveStored(IReadOnlyCollection<AppointmentReminder> reminders)
    {
        Context.GetSharedPreferences(StoreName, FileCreationMode.Private)!
            .Edit()!.PutString(StoreKey, JsonSerializer.Serialize(reminders))!.Apply();
    }

    private static PendingIntent CreatePendingIntent(AppointmentReminder reminder)
    {
        var intent = new Intent(Context, typeof(AppointmentReminderReceiver));
        intent.SetAction("mx.uts.filacero.REMINDER." + reminder.Id);
        intent.PutExtra(IdExtra, reminder.Id);
        intent.PutExtra(BodyExtra, reminder.Body);
        // Identificador estable y no negativo: la acción contiene el UUID completo.
        var requestCode = reminder.Id.GetHashCode(StringComparison.Ordinal) & 0x7fffffff;
        return PendingIntent.GetBroadcast(Context, requestCode, intent,
            PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)!;
    }

    internal static void Schedule(AppointmentReminder reminder)
    {
        if (reminder.WhenUtc <= DateTimeOffset.UtcNow) return;
        var alarm = (AlarmManager)Context.GetSystemService(Context.AlarmService)!;
        var intent = CreatePendingIntent(reminder);
        var time = reminder.WhenUtc.ToUnixTimeMilliseconds();
        try
        {
            // En Android 12+ la alarma exacta puede requerir autorización adicional.
            if (Build.VERSION.SdkInt < BuildVersionCodes.S || alarm.CanScheduleExactAlarms())
                alarm.SetExactAndAllowWhileIdle(AlarmType.RtcWakeup, time, intent);
            else
                alarm.SetAndAllowWhileIdle(AlarmType.RtcWakeup, time, intent);
        }
        catch (Java.Lang.SecurityException)
        {
            alarm.SetAndAllowWhileIdle(AlarmType.RtcWakeup, time, intent);
        }
    }

    internal static void Cancel(AppointmentReminder reminder)
    {
        var alarm = (AlarmManager)Context.GetSystemService(Context.AlarmService)!;
        var intent = CreatePendingIntent(reminder);
        alarm.Cancel(intent);
        intent.Cancel();
    }

    public Task ReplaceAsync(IReadOnlyCollection<AppointmentReminder> upcoming)
    {
        // Diferencial: evita cancelar/programar nuevamente una alerta en cada refresco.
        var old = ReadStored().ToDictionary(r => r.Id, StringComparer.Ordinal);
        var current = upcoming.ToDictionary(r => r.Id, StringComparer.Ordinal);
        foreach (var existing in old.Values)
            if (!current.TryGetValue(existing.Id, out var newer) || newer != existing)
                Cancel(existing);
        foreach (var next in upcoming)
            if (!old.TryGetValue(next.Id, out var previous) || previous != next)
                Schedule(next);
        SaveStored(upcoming);
        return Task.CompletedTask;
    }

    public Task CancelAllAsync()
    {
        foreach (var reminder in ReadStored()) Cancel(reminder);
        SaveStored([]);
        return Task.CompletedTask;
    }

    internal static void ShowNotification(Context context, string id, string body)
    {
        var manager = (NotificationManager)context.GetSystemService(Context.NotificationService)!;
        if (Build.VERSION.SdkInt >= BuildVersionCodes.O)
        {
            var channel = new NotificationChannel(ChannelId, "Recordatorios de citas", NotificationImportance.High)
            {
                Description = "Avisos de FilaCero una hora antes de la cita"
            };
            manager.CreateNotificationChannel(channel);
        }
        if (Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu &&
            context.CheckSelfPermission(Android.Manifest.Permission.PostNotifications) != Android.Content.PM.Permission.Granted)
            return;
        var openIntent = new Intent(context, typeof(FilaCero.Mobile.MainActivity));
        openIntent.SetFlags(ActivityFlags.SingleTop | ActivityFlags.ClearTop);
        var openPending = PendingIntent.GetActivity(context, 0, openIntent,
            PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);
#pragma warning disable CA1422
        var builder = Build.VERSION.SdkInt >= BuildVersionCodes.O
            ? new Notification.Builder(context, ChannelId)
            : new Notification.Builder(context);
#pragma warning restore CA1422
        var notification = builder
            .SetContentTitle("FilaCero · Recordatorio de cita")
            .SetContentText(body)
            .SetSmallIcon(Android.Resource.Drawable.IcDialogInfo)
            .SetAutoCancel(true)
            .SetContentIntent(openPending)
            .Build();
        manager.Notify(id.GetHashCode(StringComparison.Ordinal) & 0x7fffffff, notification);
    }
}

[BroadcastReceiver(Enabled = true, Exported = false)]
public sealed class AppointmentReminderReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent is null) return;
        var id = intent.GetStringExtra(AndroidReminderScheduler.IdExtra);
        if (string.IsNullOrWhiteSpace(id)) return;
        // Comprobar que el recordatorio sigue registrado. Si fue cancelado, ignorar.
        var stored = AndroidReminderScheduler.ReadStored();
        var reminder = stored.FirstOrDefault(r => r.Id == id);
        if (reminder is null) return;
        AndroidReminderScheduler.ShowNotification(context, id, reminder.Body);
        stored.RemoveAll(r => r.Id == id);
        AndroidReminderScheduler.SaveStored(stored);
    }
}

[BroadcastReceiver(Enabled = true, Exported = true)]
[IntentFilter(new[] { Intent.ActionBootCompleted })]
public sealed class AppointmentBootReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (intent?.Action != Intent.ActionBootCompleted) return;
        foreach (var reminder in AndroidReminderScheduler.ReadStored())
            AndroidReminderScheduler.Schedule(reminder);
    }
}
#endif
