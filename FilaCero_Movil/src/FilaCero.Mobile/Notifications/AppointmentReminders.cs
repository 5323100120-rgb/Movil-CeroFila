using System.Globalization;
using FilaCero.Mobile.Services;

namespace FilaCero.Mobile.Notifications;

public sealed record AppointmentReminder(string Id, DateTimeOffset WhenUtc, string Body);

public interface INotificationScheduler
{
    Task<bool> RequestPermissionAsync();
    Task<bool> HasPermissionAsync();
    Task ReplaceAsync(IReadOnlyCollection<AppointmentReminder> upcoming);
    Task CancelAllAsync();
}

/// <summary>Recordatorios locales por cita confirmada (no requieren servidor de notificaciones).</summary>
public sealed class AppointmentReminders(INotificationScheduler scheduler)
{
    private static readonly TimeZoneInfo ClinicZone = GetClinicZone();
    public string Status { get; private set; } = "Permiso pendiente: activa las notificaciones para FilaCero.";

    private static TimeZoneInfo GetClinicZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("America/Hermosillo"); }
        catch (TimeZoneNotFoundException)
        {
            // Sonora usa UTC-7 durante todo el año; la API aplica esa zona al agendar.
            return TimeZoneInfo.CreateCustomTimeZone("Sonora UTC-07", TimeSpan.FromHours(-7), "Sonora", "Sonora");
        }
    }

    public async Task<bool> RequestPermissionAsync()
    {
        var allowed = await scheduler.RequestPermissionAsync();
        Status = allowed ? "Notificaciones autorizadas." : "Notificaciones desactivadas en este teléfono.";
        return allowed;
    }

    public async Task SyncAsync(IEnumerable<CitaDto> appointments)
    {
        if (!await scheduler.HasPermissionAsync())
        {
            Status = "Activa los permisos de notificaciones para recibir recordatorios.";
            // No borres la programación si se revocó temporalmente el permiso.
            return;
        }
        var now = DateTimeOffset.UtcNow;
        var upcoming = new List<AppointmentReminder>();
        foreach (var item in appointments)
        {
            if (!string.Equals(item.EstadoRegistro, "Agendada", StringComparison.OrdinalIgnoreCase))
                continue;
            if (!DateOnly.TryParseExact(item.Fecha, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                continue;
            if (!TimeOnly.TryParse(item.Hora, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
                continue;
            var localDateTime = DateTime.SpecifyKind(date.ToDateTime(time), DateTimeKind.Unspecified);
            if (ClinicZone.IsInvalidTime(localDateTime)) continue;
            var triggerUtc = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(localDateTime, ClinicZone), TimeSpan.Zero).AddHours(-1);
            // Una cita ya a menos de una hora no crea notificación tardía o repetitiva.
            if (triggerUtc <= now) continue;
            upcoming.Add(new AppointmentReminder(item.Id.ToString("N"), triggerUtc,
                $"Tu cita en FilaCero es a las {item.HoraCorta} (hora de Sonora)."));
        }
        await scheduler.ReplaceAsync(upcoming);
        Status = $"Recordatorios activos · {upcoming.Count} cita(s) con aviso programado.";
    }

    public async Task CancelAllAsync()
    {
        await scheduler.CancelAllAsync();
        Status = "Recordatorios cancelados en este dispositivo.";
    }
}
