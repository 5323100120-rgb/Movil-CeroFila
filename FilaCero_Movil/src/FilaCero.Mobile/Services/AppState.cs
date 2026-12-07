using System.Text.Json;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Storage;
using FilaCero.Mobile.Notifications;

namespace FilaCero.Mobile.Services;

/// <summary>Cliente exclusivamente para cuentas con rol usuario; no carga pantallas admin.</summary>
public sealed class AppState(AppointmentReminders reminders)
{
    private const string TokenKey = "fc_mobile_api_token_v2";
    private const string UserKey = "fc_mobile_api_usuario_v2";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly HashSet<Guid> _unavailableAppointments = [];
    private readonly SemaphoreSlim _loadGate = new(1, 1);

    public event EventHandler? Changed;
    public string ServerUrl { get; private set; } = "";
    public string? SessionToken { get; private set; }
    public UsuarioDto? User { get; private set; }
    public List<SucursalDto> Branches { get; private set; } = [];
    public List<CitaDto> Appointments { get; private set; } = [];
    public Guid? SelectedAppointmentId { get; private set; }
    public CitaDto? SelectedAppointment => Appointments.FirstOrDefault(a => a.Id == SelectedAppointmentId);
    public string Notice { get; private set; } = "Consulta tus citas y recibe recordatorios en tu teléfono.";
    public string ConnectionStatus { get; private set; } = "Sin verificar";
    public bool Ready { get; private set; }
    public bool IsAuthenticated => User is not null && IsRegularUser(User.Rol) && !string.IsNullOrWhiteSpace(SessionToken);

    private static bool IsRegularUser(string? role) => string.Equals(role, "usuario", StringComparison.OrdinalIgnoreCase);
    public void Notify() => MainThread.BeginInvokeOnMainThread(() => Changed?.Invoke(this, EventArgs.Empty));
    public void SetNotice(string message) { Notice = message; Notify(); }
    public void SetConnection(string status) { ConnectionStatus = status; Notify(); }

    public async Task InitializeAsync()
    {
        if (Ready) return;
        try
        {
            ServerUrl = ApiConfiguration.ResolveBaseUrl();
            // Cada arranque en frío requiere iniciar sesión de nuevo.
            // No cancelar recordatorios aquí: deben funcionar con la app cerrada.
            SessionToken = null;
            User = null;
            SecureStorage.Default.Remove(TokenKey);
            SecureStorage.Default.Remove(UserKey);
        }
        catch (Exception)
        {
            SessionToken = null; User = null;
            Notice = "No se pudo restaurar la sesión. Inicia sesión nuevamente.";
        }
        Ready = true;
        Notify();
    }

    public async Task SetSessionAsync(AutenticacionDto auth)
    {
        if (!IsRegularUser(auth.Usuario.Rol))
            throw new InvalidOperationException("Esta aplicación es exclusiva para usuarios comunes. Las cuentas de administrador deben ingresar desde la PWA.");
        await reminders.CancelAllAsync();
        await SecureStorage.Default.SetAsync(TokenKey, auth.Token);
        await SecureStorage.Default.SetAsync(UserKey, JsonSerializer.Serialize(auth.Usuario, Json));
        SessionToken = auth.Token;
        User = auth.Usuario;
        Appointments = [];
        _unavailableAppointments.Clear();
        SelectedAppointmentId = null;
        SetNotice("Sesión iniciada. Tus datos se consultan mediante la API pública.");
    }

    public async Task SignOutAsync(string? message = null)
    {
        // No se dejan alarmas de citas privadas en el dispositivo al cerrar sesión.
        try { await reminders.CancelAllAsync(); }
        catch (Exception) { /* No impedir el cierre de sesión por un fallo de notificaciones. */ }
        SecureStorage.Default.Remove(TokenKey);
        SecureStorage.Default.Remove(UserKey);
        SessionToken = null;
        User = null;
        Appointments = [];
        _unavailableAppointments.Clear();
        SelectedAppointmentId = null;
        SetNotice(message ?? "Sesión cerrada correctamente.");
    }

    public void SelectAppointment(Guid id)
    {
        if (Appointments.Any(a => a.Id == id))
        {
            SelectedAppointmentId = id;
            Notify();
        }
    }

    public async Task TryEnableRemindersAsync()
    {
        try
        {
            if (await reminders.RequestPermissionAsync())
                await reminders.SyncAsync(Appointments);
            else SetNotice("Habilita las notificaciones de FilaCero en los ajustes del teléfono para recibir recordatorios.");
        }
        catch (Exception ex) { SetNotice("No se pudieron activar los recordatorios: " + ex.Message); }
    }

    public async Task AddBookedAppointmentAsync(CitaDto appointment)
    {
        Appointments = Appointments.Where(a => a.Id != appointment.Id).Prepend(appointment).ToList();
        SelectedAppointmentId = appointment.Id;
        Notify();
        await TryEnableRemindersAsync();
    }

    private async Task SyncRemindersWithoutBlockingAsync()
    {
        try { await reminders.SyncAsync(Appointments); }
        catch (Exception ex) { SetNotice("No se pudieron actualizar los recordatorios: " + ex.Message); }
    }

    public async Task RefreshAsync(FilaCeroApi api)
    {
        await InitializeAsync();
        await _loadGate.WaitAsync();
        try
        {
            try
            {
                Branches = await api.GetBranchesAsync();
                SetConnection("Conectado");
            }
            catch (ApiException ex)
            {
                SetConnection("Sin conexión"); SetNotice(ex.Message);
                if (!IsAuthenticated) return;
            }
            if (!IsAuthenticated) return;
            try
            {
                var profile = await api.GetProfileAsync();
                if (!IsRegularUser(profile.Rol))
                {
                    await SignOutAsync("Acceso administrativo exclusivo de la PWA.");
                    return;
                }
                User = new UsuarioDto(profile.Id, profile.Nombre, profile.Correo, profile.Rol);
                Appointments = (await api.GetMyAppointmentsAsync()).Where(a => !_unavailableAppointments.Contains(a.Id)).ToList();
                if (SelectedAppointmentId is null || !Appointments.Any(a => a.Id == SelectedAppointmentId))
                    SelectedAppointmentId = Appointments.FirstOrDefault()?.Id;
                await SyncRemindersWithoutBlockingAsync();
                SetConnection("Conectado");
            }
            catch (ApiException ex) when (ex.StatusCode == 401)
            {
                if (IsAuthenticated) await SignOutAsync("Tu sesión venció. Inicia sesión otra vez.");
            }
            catch (ApiException ex)
            {
                SetConnection("Sin conexión"); SetNotice(ex.Message);
            }
        }
        finally { _loadGate.Release(); Notify(); }
    }

    public async Task RemoveUnavailableAppointmentAsync(Guid id)
    {
        _unavailableAppointments.Add(id);
        Appointments = Appointments.Where(a => a.Id != id).ToList();
        if (SelectedAppointmentId == id) SelectedAppointmentId = Appointments.FirstOrDefault(a => a.EsActiva)?.Id;
        Notify();
        await SyncRemindersWithoutBlockingAsync();
    }

    public async Task RefreshAppointmentsAsync(FilaCeroApi api)
    {
        await _loadGate.WaitAsync();
        try
        {
        if (!IsAuthenticated) return;
        var previous = SelectedAppointmentId;
        Appointments = (await api.GetMyAppointmentsAsync()).Where(a => !_unavailableAppointments.Contains(a.Id)).ToList();
        SelectedAppointmentId = Appointments.Any(a => a.Id == previous)
            ? previous : Appointments.FirstOrDefault()?.Id;
        await SyncRemindersWithoutBlockingAsync();
        SetConnection("Conectado");
        Notify();
        }
        finally { _loadGate.Release(); }
    }
}
