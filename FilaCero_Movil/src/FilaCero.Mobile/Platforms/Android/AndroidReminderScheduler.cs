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
    internal const string ExactAlarmPermissionChanged = "android.app.action.SCHEDULE_EXACT_ALARM_PERMISSION_STATE_CHANGED";
    internal const string StoreName = "filacero_reminders_v1";
    internal const string StoreKey = "reminders";

    internal static Context Context => AndroidApp.Context;
    private static AlarmManager Alarm => (AlarmManager)Context.GetSystemService(Context.AlarmService)!;
    internal static bool CanScheduleExactly =>
        Build.VERSION.SdkInt < BuildVersionCodes.S || Alarm.CanScheduleExactAlarms();

    internal static void OpenExactAlarmSettings()
    {
        var intent = new Intent("android.settings.REQUEST_SCHEDULE_EXACT_ALARM",
            Android.Net.Uri.Parse("package:" + Context.PackageName));
        intent.AddFlags(ActivityFlags.NewTask);
        Context.StartActivity(intent);
    }

    public Task<bool> HasPermissionAsync() => CheckPermissionAsync();
    private static async Task<bool> CheckPermissionAsync()
    {
        if (Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu &&
            await Permissions.CheckStatusAsync<Permissions.PostNotifications>() != PermissionStatus.Granted)
            return false;

        var manager = (NotificationManager)Context.GetSystemService(Context.NotificationService)!;
        return manager.AreNotificationsEnabled() &&
            (Build.VERSION.SdkInt < BuildVersionCodes.O ||
             manager.GetNotificationChannel(ChannelId)?.Importance != NotificationImportance.None);
    }

    public async Task<bool> RequestPermissionAsync()
    {
        if (Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu)
            await MainThread.InvokeOnMainThreadAsync(() => Permissions.RequestAsync<Permissions.PostNotifications>());
        return await CheckPermissionAsync();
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
        // La acción identifica la cita incluso cuando Android reinicia el proceso.
        return PendingIntent.GetBroadcast(Context, 0, intent,
            PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)!;
    }

    internal static void Schedule(AppointmentReminder reminder)
    {
        if (reminder.WhenUtc <= DateTimeOffset.UtcNow) return;
        var alarm = Alarm;
        var intent = CreatePendingIntent(reminder);
        var time = reminder.WhenUtc.ToUnixTimeMilliseconds();
        try
        {
            // En Android 12+ la alarma exacta puede requerir autorización adicional.
            if (CanScheduleExactly)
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
        var intent = CreatePendingIntent(reminder);
        Alarm.Cancel(intent);
        intent.Cancel();
    }

    public Task ReplaceAsync(IReadOnlyCollection<AppointmentReminder> upcoming)
    {
        var previous = ReadStored();
        var current = upcoming.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        SaveStored(upcoming);
        foreach (var existing in previous)
            if (!current.Contains(existing.Id))
                Cancel(existing);
        foreach (var next in upcoming)
            Schedule(next);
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
        manager.Notify(id, 0, notification);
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
        if (reminder is null || DateTimeOffset.UtcNow < reminder.WhenUtc) return;
        if (DateTimeOffset.UtcNow >= reminder.WhenUtc.AddHours(1))
        {
            stored.Remove(reminder);
            AndroidReminderScheduler.SaveStored(stored);
            return;
        }
        AndroidReminderScheduler.ShowNotification(context, id, reminder.Body);
        stored.RemoveAll(r => r.Id == id);
        AndroidReminderScheduler.SaveStored(stored);
    }
}

[BroadcastReceiver(Enabled = true, Exported = true)]
[IntentFilter(new[] { Intent.ActionBootCompleted, Intent.ActionMyPackageReplaced, AndroidReminderScheduler.ExactAlarmPermissionChanged })]
public sealed class AppointmentBootReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (intent?.Action is not (Intent.ActionBootCompleted or Intent.ActionMyPackageReplaced
            or AndroidReminderScheduler.ExactAlarmPermissionChanged)) return;
        if (intent.Action == AndroidReminderScheduler.ExactAlarmPermissionChanged &&
            !AndroidReminderScheduler.CanScheduleExactly) return;
        foreach (var reminder in AndroidReminderScheduler.ReadStored())
            AndroidReminderScheduler.Schedule(reminder);
    }
}
#endif
