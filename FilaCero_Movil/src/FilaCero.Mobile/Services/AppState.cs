using System.Text.Json;
using FilaCero.Mobile.Notifications;

namespace FilaCero.Mobile.Services;

/// <summary>Cliente exclusivamente para cuentas con rol usuario; no carga pantallas admin.</summary>
public sealed class AppState(AppointmentReminders reminders, ISessionStorage storage)
{
    private const string SessionKey = "fc_mobile_session_v3";
    private const string TokenKey = "fc_mobile_api_token_v2";
    private const string UserKey = "fc_mobile_api_usuario_v2";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly HashSet<Guid> _unavailableAppointments = [];
    private readonly SemaphoreSlim _loadGate = new(1, 1);
    private Task? _initialization;
    private const string FolioKey = "fc_mobile_folio_v1";
    private DateTimeOffset _expires;
    private CitaDto? _offlineFolio;
    private bool _hasAppointmentSnapshot;
    private CancellationTokenSource? _expiryTimer;
    private readonly SemaphoreSlim _storageGate = new(1, 1);
    private sealed record OfflineData(Guid Owner, CitaDto? Folio, Guid[] Unavailable);

    public event EventHandler? Changed;
    public string ServerUrl { get; private set; } = "";
    public string? SessionToken { get; private set; }
    public UsuarioDto? User { get; private set; }
    public List<SucursalDto> Branches { get; private set; } = [];
    public List<CitaDto> Appointments { get; private set; } = [];
    public Guid? SelectedAppointmentId { get; private set; }
    public CitaDto? SelectedAppointment => Appointments.FirstOrDefault(a => a.Id == SelectedAppointmentId);
    public IReadOnlyList<CitaDto> FolioAppointments => !IsAuthenticated ? [] :
        !_hasAppointmentSnapshot && Appointments.Count == 0 && _offlineFolio is { } folio ? [folio] : Appointments;
    public string Notice { get; private set; } = "Consulta tus citas y recibe recordatorios en tu teléfono.";
    public string ConnectionStatus { get; private set; } = "Sin verificar";
    public bool Ready { get; private set; }
    public bool IsAuthenticated => User is not null && _expires > DateTimeOffset.UtcNow && !string.IsNullOrWhiteSpace(SessionToken);

    public void Notify() => storage.Dispatch(() => Changed?.Invoke(this, EventArgs.Empty));
    public void SetNotice(string message) { Notice = message; Notify(); }
    public void SetConnection(string status) { ConnectionStatus = status; Notify(); }

    public Task InitializeAsync() => _initialization ??= RestoreSessionAsync();

    private async Task RestoreSessionAsync()
    {
        try
        {
            ServerUrl = ApiConfiguration.ResolveBaseUrl();
            var stored = await storage.ReadAsync(SessionKey);
            var session = stored is null ? null : JsonSerializer.Deserialize<AutenticacionDto>(stored, Json);
            if (PatientSession.IsValid(session, DateTimeOffset.UtcNow))
            {
                SessionToken = session!.Token;
                User = session.Usuario;
                _expires = session.ExpiraEn;
                WatchExpiration();
                try
                {
                    var json = await storage.ReadAsync(FolioKey);
                    var offline = json is null ? null : JsonSerializer.Deserialize<OfflineData>(json, Json);
                    if (offline is not null && offline.Owner == User.Id)
                    {
                        _unavailableAppointments.UnionWith(offline.Unavailable ?? []);
                        if (offline.Folio is { } folio && !_unavailableAppointments.Contains(folio.Id))
                        {
                            _offlineFolio = folio;
                        }
                    }
                }
                catch (Exception) { storage.Remove(FolioKey); }
            }
            else
            {
                await SignOutAsync(stored is null ? Notice : "Tu sesión venció. Inicia sesión otra vez.");
            }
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
        if (!PatientSession.IsValid(auth, DateTimeOffset.UtcNow))
            throw new InvalidOperationException("Se requiere una sesión vigente de paciente para acceder a esta aplicación.");
        await SignOutAsync();
        await storage.WriteAsync(SessionKey, JsonSerializer.Serialize(auth, Json));
        _expires = auth.ExpiraEn;
        SessionToken = auth.Token;
        User = auth.Usuario;
        WatchExpiration();
        Appointments = [];
        _unavailableAppointments.Clear();
        SelectedAppointmentId = null;
        SetNotice("Sesión iniciada. Tus datos se consultan mediante la API pública.");
    }

    private void ClearStoredSession()
    {
        storage.Remove(TokenKey);
        storage.Remove(UserKey);
        storage.Remove(SessionKey);
        storage.Remove(FolioKey);
    }

    public async Task SignOutAsync(string? message = null)
    {
        _expiryTimer?.Cancel();
        _expiryTimer = null;
        SessionToken = null;
        User = null;
        Appointments = [];
        _offlineFolio = null;
        _hasAppointmentSnapshot = false;
        _unavailableAppointments.Clear();
        SelectedAppointmentId = null;
        await _storageGate.WaitAsync();
        try { ClearStoredSession(); }
        catch (Exception) { message = "La sesión se cerró, pero no se pudo limpiar el almacenamiento seguro."; }
        finally { _storageGate.Release(); }
        // No se dejan alarmas de citas privadas en el dispositivo al cerrar sesión.
        try { await reminders.CancelAllAsync(); }
        catch (Exception) { /* No impedir el cierre de sesión por un fallo de notificaciones. */ }
        SetNotice(message ?? "Sesión cerrada correctamente.");
    }

    private void WatchExpiration()
    {
        _expiryTimer?.Cancel();
        var timer = new CancellationTokenSource();
        _expiryTimer = timer;
        _ = ExpireAsync(timer, _expires);
    }

    private async Task ExpireAsync(CancellationTokenSource timer, DateTimeOffset expires)
    {
        try
        {
            while (expires > DateTimeOffset.UtcNow)
            {
                var remaining = expires - DateTimeOffset.UtcNow;
                if (remaining <= TimeSpan.Zero) break;
                await Task.Delay(remaining > TimeSpan.FromDays(1) ? TimeSpan.FromDays(1) : remaining, timer.Token);
            }
            storage.Dispatch(() =>
            {
                if (_expiryTimer == timer)
                    _ = SignOutAsync("Tu sesión venció. Inicia sesión otra vez.");
            });
        }
        catch (OperationCanceledException) { }
    }

    public void SelectAppointment(Guid id)
    {
        if (Appointments.Any(a => a.Id == id))
        {
            SelectedAppointmentId = id;
            Notify();
        }
    }

    public async Task<bool> TryEnableRemindersAsync()
    {
        try
        {
            if (await reminders.RequestPermissionAsync())
            {
                if (IsAuthenticated && (_hasAppointmentSnapshot || Appointments.Count > 0))
                    await reminders.SyncAsync(Appointments);
                return true;
            }
            await reminders.CancelAllAsync();
            SetNotice("Habilita las notificaciones de FilaCero en los ajustes del teléfono para recibir recordatorios.");
        }
        catch (Exception ex) { SetNotice("No se pudieron activar los recordatorios: " + ex.Message); }
        return false;
    }

    public async Task AddBookedAppointmentAsync(CitaDto appointment)
    {
        if (!IsAuthenticated) return;
        Appointments = Appointments.Where(a => a.Id != appointment.Id).Prepend(appointment).ToList();
        SelectedAppointmentId = appointment.Id;
        Notify();
        await SaveOfflineAsync();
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
            var token = SessionToken;
            try
            {
                var profile = await api.GetProfileAsync();
                if (token != SessionToken) return;
                if (!PatientSession.IsPatient(profile.Rol) || profile.Id != User?.Id)
                {
                    await SignOutAsync("Acceso administrativo exclusivo de la PWA.");
                    return;
                }
                var appointments = await api.GetMyAppointmentsAsync();
                if (token != SessionToken) return;
                User = new UsuarioDto(profile.Id, profile.Nombre, profile.Correo, profile.Rol);
                SetAppointments(appointments);
                if (SelectedAppointmentId is null || !Appointments.Any(a => a.Id == SelectedAppointmentId))
                    SelectedAppointmentId = Appointments.FirstOrDefault()?.Id;
                await SyncRemindersWithoutBlockingAsync();
                await SaveOfflineAsync();
                if (token == SessionToken) SetConnection("Conectado");
            }
            catch (ApiException ex) when (ex.StatusCode == 401)
            {
                // La API ya cerró la sesión si el servidor rechazó el token actual.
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
        if (!IsAuthenticated) return;
        _unavailableAppointments.Add(id);
        if (_offlineFolio?.Id == id) _offlineFolio = null;
        Appointments = Appointments.Where(a => a.Id != id).ToList();
        if (SelectedAppointmentId == id) SelectedAppointmentId = Appointments.FirstOrDefault(a => a.EsActiva)?.Id;
        Notify();
        await SyncRemindersWithoutBlockingAsync();
        await SaveOfflineAsync();
    }

    public async Task CancelAppointmentAsync(FilaCeroApi api, Guid id)
    {
        var token = SessionToken;
        try
        {
            await api.CancelAsync(id);
        }
        catch (ApiException ex) when (IsAppointmentUnavailable(ex))
        {
            if (token == SessionToken) await RemoveUnavailableAppointmentAsync(id);
            throw;
        }
        if (token == SessionToken) await RemoveUnavailableAppointmentAsync(id);
    }

    internal static bool IsAppointmentUnavailable(ApiException error) =>
        error.StatusCode == 404 || (error.StatusCode is 400 or 409 &&
            error.Message.Contains("No existe una cita agendada tuya", StringComparison.OrdinalIgnoreCase));

    public async Task RefreshAppointmentsAsync(FilaCeroApi api)
    {
        await _loadGate.WaitAsync();
        try
        {
            if (!IsAuthenticated) return;
            var token = SessionToken;
            var previous = SelectedAppointmentId;
            var appointments = await api.GetMyAppointmentsAsync();
            if (token != SessionToken) return;
            SetAppointments(appointments);
            SelectedAppointmentId = Appointments.Any(a => a.Id == previous)
                ? previous : Appointments.FirstOrDefault()?.Id;
            await SyncRemindersWithoutBlockingAsync();
            await SaveOfflineAsync();
            SetConnection("Conectado");
        }
        finally { _loadGate.Release(); }
    }

    private void SetAppointments(IEnumerable<CitaDto> appointments)
    {
        Appointments = appointments.Where(a => !a.IsUnavailable &&
            (a.IsCancelled || !_unavailableAppointments.Contains(a.Id))).ToList();
        _hasAppointmentSnapshot = true;
        _offlineFolio = null;
    }
    private async Task SaveOfflineAsync()
    {
        var token = SessionToken;
        await _storageGate.WaitAsync();
        try
        {
            if (token != SessionToken || !IsAuthenticated || User is not { } user) return;
            var latest = Appointments.Where(a => !a.IsUnavailable && !a.IsCancelled)
                .OrderByDescending(a => a.CreadaEn).FirstOrDefault() ?? _offlineFolio;
            var offline = new OfflineData(user.Id, latest is null ? null : latest with { Triaje = null },
                _unavailableAppointments.ToArray());
            await storage.WriteAsync(FolioKey, JsonSerializer.Serialize(offline, Json));
        }
        catch (Exception) { SetNotice("No se pudo guardar el folio para consultarlo sin conexión."); }
        finally { _storageGate.Release(); }
    }
}

