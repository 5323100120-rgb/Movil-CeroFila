using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using System.Net;
using System.Net.Http.Json;
using FilaCero.Mobile.Notifications;
using FilaCero.Mobile.Services;
using Xunit;

namespace FilaCero.Tests;

public sealed class MobileTests
{
    private static readonly Guid Patient = Guid.Parse("12345678-1234-1234-1234-123456789012");
    private static readonly Guid Appointment = Guid.Parse("abcdef01-1234-1234-1234-123456789012");
    private static AutenticacionDto Session(string role = "usuario", Guid? owner = null) =>
        new("fixture.bearer.value", DateTimeOffset.UtcNow.AddHours(1),
            new(owner ?? Patient, "Paciente Prueba", "paciente@example.test", role));
    private static CitaDto Visit(string status = "Agendada") =>
        new(Appointment, "clinica", "Clínica ficticia", "2099-07-10", "10:30:00", status, DateTimeOffset.UtcNow, null);

    private sealed class Store : ISessionStorage
    {
        internal Dictionary<string, string> Data { get; } = [];
        public Task<string?> ReadAsync(string key) => Task.FromResult(Data.GetValueOrDefault(key));
        public Task WriteAsync(string key, string value) { Data[key] = value; return Task.CompletedTask; }
        public void Remove(string key) => Data.Remove(key);
        public void Dispatch(Action action) => action();
    }

    private sealed class Scheduler : INotificationScheduler
    {
        internal bool Allowed = true;
        internal IReadOnlyCollection<AppointmentReminder> Alarms = [];
        public Task<bool> RequestPermissionAsync() => Task.FromResult(Allowed);
        public Task<bool> HasPermissionAsync() => Task.FromResult(Allowed);
        public Task ReplaceAsync(IReadOnlyCollection<AppointmentReminder> upcoming) { Alarms = upcoming; return Task.CompletedTask; }
        public Task CancelAllAsync() => ReplaceAsync([]);
    }

    private sealed class Transport(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => respond(request, ct);
    }

    private static HttpResponseMessage Response<T>(T body, HttpStatusCode code = HttpStatusCode.OK) =>
        new(code) { Content = JsonContent.Create(body) };

    [Theory]
    [InlineData("persona@example.test", true)]
    [InlineData("persona@ejemplo", false)]
    [InlineData("dos espacios@example.test", false)]
    public void AuthEmail(string email, bool valid) => Assert.Equal(valid, AuthFormRules.Email(email) is null);

    [Fact]
    public void AuthFormRulesMatchRegistrationAndLogin()
    {
        Assert.Null(AuthFormRules.Name("Ana Pérez"));
        Assert.NotNull(AuthFormRules.Name("Ana 123"));
        Assert.Null(AuthFormRules.Phone(null));
        Assert.NotNull(AuthFormRules.Phone("123"));
        Assert.Null(AuthFormRules.Password("paciente8", true));
        Assert.Null(AuthFormRules.Password("legado", false));
        Assert.NotNull(AuthFormRules.Password(new string('á', 36) + "1", true));
        Assert.NotNull(AuthFormRules.Confirmation("paciente8", "distinta8"));
    }

    [Theory]
    [InlineData("admin")]
    [InlineData("recepcion")]
    [InlineData("")]
    public async Task RejectsNonPatientRole(string role)
    {
        var state = new AppState(new(new Scheduler()), new Store());
        await state.InitializeAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => state.SetSessionAsync(Session(role)));
        Assert.False(state.IsAuthenticated);
    }

    [Fact]
    public async Task ExpiredSessionAndLegacyKeysAreCleared()
    {
        var store = new Store();
        var state = new AppState(new(new Scheduler()), store);
        await state.InitializeAsync();
        await state.SetSessionAsync(Session());
        var key = Assert.Single(store.Data).Key;
        store.Data[key] = System.Text.Json.JsonSerializer.Serialize(Session() with { ExpiraEn = DateTimeOffset.UtcNow.AddMinutes(-1) });
        store.Data["fc_mobile_api_token_v2"] = "legacy-fixture";
        var restored = new AppState(new(new Scheduler()), store);
        await restored.InitializeAsync();
        Assert.False(restored.IsAuthenticated);
        Assert.Empty(store.Data);
        await state.SignOutAsync();
    }

    [Fact]
    public async Task OpenSessionExpiresAndClearsItsProtectedData()
    {
        var store = new Store();
        var state = new AppState(new(new Scheduler()), store);
        await state.InitializeAsync();
        await state.SetSessionAsync(Session() with { ExpiraEn = DateTimeOffset.UtcNow.AddSeconds(1) });
        await state.AddBookedAppointmentAsync(Visit());
        var expired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        state.Changed += (_, _) =>
        {
            if (state.SessionToken is null && store.Data.Count == 0) expired.TrySetResult();
        };
        if (state.SessionToken is null && store.Data.Count == 0) expired.TrySetResult();
        await expired.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(state.IsAuthenticated);
        Assert.Empty(state.FolioAppointments);
    }

    [Fact]
    public async Task OfflineFolioRestoresAndIsIsolatedByOwner()
    {
        var store = new Store();
        var reminders = new AppointmentReminders(new Scheduler());
        var state = new AppState(reminders, store);
        await state.InitializeAsync();
        await state.SetSessionAsync(Session());
        await state.AddBookedAppointmentAsync(Visit() with
        {
            Id = Guid.NewGuid(),
            CreadaEn = DateTimeOffset.UtcNow.AddMinutes(-5)
        });
        await state.AddBookedAppointmentAsync(Visit());
        var restored = new AppState(reminders, store);
        await restored.InitializeAsync();
        Assert.Empty(restored.Appointments);
        Assert.Equal("FC-ABCDEF01", Assert.Single(restored.FolioAppointments).Folio);
        var sessionKey = Assert.Single(store.Data.Keys, key => key.Contains("session"));
        store.Data[sessionKey] = System.Text.Json.JsonSerializer.Serialize(Session(owner: Guid.NewGuid()));
        var anotherPatient = new AppState(reminders, store);
        await anotherPatient.InitializeAsync();
        Assert.Empty(anotherPatient.FolioAppointments);
        await anotherPatient.SignOutAsync();
        Assert.Empty(store.Data);
        await restored.SignOutAsync();
        await state.SignOutAsync();
    }

    [Fact]
    public async Task ReminderIsOneHourBeforeSonoraTimeAndDeniedPermissionClearsIt()
    {
        var scheduler = new Scheduler();
        var reminders = new AppointmentReminders(scheduler);
        await reminders.SyncAsync([Visit()]);
        Assert.Equal(new DateTimeOffset(2099, 7, 10, 16, 30, 0, TimeSpan.Zero), Assert.Single(scheduler.Alarms).WhenUtc);
        await reminders.SyncAsync([Visit("cancelada")]);
        Assert.Empty(scheduler.Alarms);
        await reminders.SyncAsync([Visit()]);
        scheduler.Allowed = false;
        Assert.False(await reminders.RequestPermissionAsync());
        await reminders.SyncAsync([Visit()]);
        Assert.Empty(scheduler.Alarms);
    }

    [Fact]
    public void FolioDownloadProducesPng()
    {
        var png = FolioImage.Create(Visit().Folio);
        using var bitmap = SkiaSharp.SKBitmap.Decode(png);
        Assert.NotNull(bitmap);
        Assert.Equal(1440, bitmap.Width);
        Assert.Equal(1680, bitmap.Height);
        Assert.Equal("FC-ABCDEF01", Visit().Folio);
    }

    [Theory]
    [InlineData(204)]
    [InlineData(404)]
    public async Task CancellationAndRestartsDoNotRestoreStaleAppointments(int cancellationStatus)
    {
        var store = new Store();
        var scheduler = new Scheduler();
        var reminders = new AppointmentReminders(scheduler);
        var state = new AppState(reminders, store);
        await state.InitializeAsync();
        await state.SetSessionAsync(Session());
        using var client = new HttpClient(new Transport((req, _) => Task.FromResult(
            req.Method == HttpMethod.Patch ? new HttpResponseMessage((HttpStatusCode)cancellationStatus) :
            Response(new[] { Visit(), Visit("Eliminada") with { Id = Guid.NewGuid() } }))));
        var api = new FilaCeroApi(state, client);
        await state.RefreshAppointmentsAsync(api);
        Assert.Single(state.Appointments);
        Assert.Single(scheduler.Alarms);
        if (cancellationStatus == 404)
            Assert.Equal(404, (await Assert.ThrowsAsync<ApiException>(() => state.CancelAppointmentAsync(api, Appointment))).StatusCode);
        else
            await state.CancelAppointmentAsync(api, Appointment);
        Assert.Empty(scheduler.Alarms);
        await state.RefreshAppointmentsAsync(api);
        Assert.Empty(state.Appointments);
        var restored = new AppState(reminders, store);
        await restored.InitializeAsync();
        await restored.RefreshAppointmentsAsync(new(restored, client));
        Assert.Empty(restored.Appointments);
        Assert.Empty(restored.FolioAppointments);
        await restored.SignOutAsync();
        await state.SignOutAsync();
    }

    [Theory]
    [InlineData("timeout")]
    [InlineData("offline")]
    [InlineData("malformed")]
    [InlineData("array-error")]
    [InlineData("server-error")]
    public async Task HandlesTransportAndApiFailures(string failure)
    {
        var state = new AppState(new(new Scheduler()), new Store());
        await state.InitializeAsync();
        using var client = new HttpClient(new Transport(async (_, ct) =>
        {
            switch (failure)
            {
                case "timeout": await Task.Delay(TimeSpan.FromSeconds(5), ct); break;
                case "offline": throw new HttpRequestException();
                case "array-error": return Response(new[] { "error" }, HttpStatusCode.BadRequest);
                case "server-error": return Response(new { mensaje = "internal fixture" }, HttpStatusCode.InternalServerError);
            }
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("invalid json") };
        })) { Timeout = TimeSpan.FromMilliseconds(150) };
        var error = await Assert.ThrowsAsync<ApiException>(() => new FilaCeroApi(state, client).HealthAsync());
        Assert.Equal(failure switch { "array-error" => 400, "server-error" => 500, _ => 0 }, error.StatusCode);
        Assert.DoesNotContain("internal fixture", error.Message);
        if (failure == "timeout") Assert.Contains("tardó", error.Message);
    }

    [Fact]
    public async Task Bearer401ClearsSessionFolioAndReminders()
    {
        var store = new Store();
        var scheduler = new Scheduler();
        var state = new AppState(new(scheduler), store);
        await state.InitializeAsync();
        await state.SetSessionAsync(Session());
        await state.AddBookedAppointmentAsync(Visit());
        using var client = new HttpClient(new Transport((req, _) =>
        {
            Assert.Equal("https", req.RequestUri!.Scheme);
            Assert.Equal("Bearer", req.Headers.Authorization?.Scheme);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));
        }));
        var error = await Assert.ThrowsAsync<ApiException>(() => new FilaCeroApi(state, client).GetMyAppointmentsAsync());
        Assert.Equal(401, error.StatusCode);
        Assert.False(state.IsAuthenticated);
        Assert.Empty(store.Data);
        Assert.Empty(state.FolioAppointments);
        Assert.Empty(scheduler.Alarms);
    }

    [Theory]
    [InlineData("admin", false)]
    [InlineData("usuario", true)]
    public async Task ProfileMustMatchPatientRoleAndIdentity(string role, bool differentOwner)
    {
        var store = new Store();
        var state = new AppState(new(new Scheduler()), store);
        await state.InitializeAsync();
        await state.SetSessionAsync(Session());
        using var client = new HttpClient(new Transport((req, _) =>
        {
            if (req.RequestUri!.AbsolutePath == "/api/sucursales")
                return Task.FromResult(Response(Array.Empty<SucursalDto>()));
            Assert.Equal("/api/auth/yo", req.RequestUri.AbsolutePath);
            return Task.FromResult(Response(new PerfilDto(differentOwner ? Guid.NewGuid() : Patient,
                "Paciente Prueba", "paciente@example.test", role)));
        }));
        await state.RefreshAsync(new(state, client));
        Assert.False(state.IsAuthenticated);
        Assert.Empty(store.Data);
    }

    [Fact]
    public async Task RestContractOverLoopbackSupportsPatientLifecycle()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        await using var server = builder.Build();
        var auth = Session();
        bool booked = false;
        server.Use(async (context, next) =>
        {
            if ((context.Request.Path.StartsWithSegments("/api/citas") || context.Request.Path == "/api/auth/yo") &&
                context.Request.Headers.Authorization.ToString() != "Bearer " + auth.Token)
            {
                context.Response.StatusCode = 401;
                return;
            }
            await next(context);
        });
        server.MapPost("/api/auth/registro", async (HttpRequest request) =>
        {
            var body = await request.ReadFromJsonAsync<System.Text.Json.JsonElement>();
            Assert.Equal("Paciente Prueba", body.GetProperty("nombreCompleto").GetString());
            Assert.False(body.TryGetProperty("telefono", out _));
            return Results.Json(auth.Usuario, statusCode: 201);
        });
        server.MapPost("/api/auth/login", async (HttpRequest request) =>
        {
            var body = await request.ReadFromJsonAsync<System.Text.Json.JsonElement>();
            Assert.Equal(auth.Usuario.Correo, body.GetProperty("correo").GetString());
            return Results.Json(auth);
        });
        server.MapGet("/api/auth/yo", () => new PerfilDto(Patient, auth.Usuario.NombreCompleto, auth.Usuario.Correo, "usuario"));
        server.MapGet("/api/sucursales", () => new[] { new SucursalDto("clinica", "Clínica ficticia", "Sonora", null) });
        server.MapGet("/api/sucursales/{branch}/disponibilidad", (string branch, string fecha) =>
            new DisponibilidadDto(branch, fecha, ["10:30"]));
        server.MapPost("/api/citas", async (HttpRequest request) =>
        {
            var body = await request.ReadFromJsonAsync<System.Text.Json.JsonElement>();
            Assert.Equal("2099-07-10", body.GetProperty("fecha").GetString());
            Assert.Equal("10:30", body.GetProperty("hora").GetString());
            booked = true;
            return Results.Json(new NuevaCitaDto(Appointment, null), statusCode: 201);
        });
        server.MapGet("/api/citas/mias", () => booked ? new[] { Visit() } : []);
        server.MapPatch("/api/citas/{id:guid}/cancelar", (Guid id) =>
        {
            Assert.Equal(Appointment, id);
            booked = false;
            return Results.NoContent();
        });
        await server.StartAsync();
        var state = new AppState(new(new Scheduler()), new Store());
        await state.InitializeAsync();
        using var client = new HttpClient();
        var api = new FilaCeroApi(state, client, new Uri(Assert.Single(server.Urls)));
        var email = auth.Usuario.Correo;
        Assert.Equal(Patient, (await api.RegisterAsync(" Paciente Prueba ", email, null, "paciente8")).Id);
        await state.SetSessionAsync(await api.LoginAsync(email, "paciente8"));
        await state.RefreshAsync(api);
        Assert.Equal(Patient, state.User!.Id);
        Assert.Single(state.Branches);
        Assert.Empty(state.Appointments);
        var date = new DateTime(2099, 7, 10);
        Assert.Equal("10:30", Assert.Single((await api.GetAvailabilityAsync("clinica", date)).Horarios));
        await Assert.ThrowsAsync<ArgumentException>(() => api.BookAsync("clinica", date, "99:99"));
        Assert.Equal(Appointment, (await api.BookAsync("clinica", date, "10:30")).Id);
        await state.RefreshAppointmentsAsync(api);
        Assert.Equal("FC-ABCDEF01", Assert.Single(state.FolioAppointments).Folio);
        await state.CancelAppointmentAsync(api, Appointment);
        await state.RefreshAppointmentsAsync(api);
        Assert.Empty(state.FolioAppointments);
        await state.SignOutAsync();
        Assert.Equal(401, (await Assert.ThrowsAsync<ApiException>(() => api.GetMyAppointmentsAsync())).StatusCode);
    }
}



