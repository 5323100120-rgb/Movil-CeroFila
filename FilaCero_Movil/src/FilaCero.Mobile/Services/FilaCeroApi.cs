using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FilaCero.Mobile.Services;

public sealed class ApiException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}

public sealed class FilaCeroApi
{
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(18)
    };
    private readonly AppState state;
    private readonly HttpClient client;
    private readonly Uri? testOrigin;

    public FilaCeroApi(AppState state) : this(state, Client) { }

    internal FilaCeroApi(AppState state, HttpClient client, Uri? testOrigin = null)
    {
        this.state = state;
        this.client = client;
        this.testOrigin = testOrigin;
    }
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private async Task<T> RequestAsync<T>(HttpMethod method, string endpoint,
        object? body = null, bool authenticated = true, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(state.ServerUrl))
            throw new ApiException(0, "Debes publicar FilaCero.Api en internet y colocar su URL HTTPS en ApiConfiguration.ProductionApiUrl.");

        using var req = new HttpRequestMessage(method, new Uri(testOrigin ?? new Uri(state.ServerUrl), endpoint));
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (body is not null) req.Content = JsonContent.Create(body, options: Json);
        var requestToken = state.SessionToken;
        if (authenticated)
        {
            if (!state.IsAuthenticated || string.IsNullOrWhiteSpace(requestToken))
                throw new ApiException(401, "Inicia sesión para continuar.");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", requestToken);
        }

        try
        {
            using var response = await client.SendAsync(req, ct);
            string payload = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
            {
                string message = $"La API respondió HTTP {(int)response.StatusCode}.";
                try
                {
                    using var doc = JsonDocument.Parse(payload);
                    var root = doc.RootElement;
                    if (root.ValueKind != JsonValueKind.Object) throw new JsonException();
                    if (root.TryGetProperty("mensaje", out var mensaje) && mensaje.ValueKind == JsonValueKind.String)
                        message = mensaje.GetString() ?? message;
                    else if (root.TryGetProperty("title", out var title) && title.ValueKind == JsonValueKind.String)
                        message = title.GetString() ?? message;
                    if (root.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Object)
                    {
                        var issues = errors.EnumerateObject()
                            .SelectMany(x => x.Value.ValueKind == JsonValueKind.Array
                                ? x.Value.EnumerateArray().Select(y => y.ToString())
                                : new[] { x.Value.ToString() });
                        message += "\n" + string.Join("\n", issues);
                    }
                }
                catch (JsonException) { /* El cuerpo puede estar vacío o no ser JSON. */ }
                if (response.StatusCode == HttpStatusCode.Unauthorized)
                {
                    message = "Sesión vencida o credenciales incorrectas. " + message;
                    if (authenticated && requestToken == state.SessionToken && state.IsAuthenticated)
                        await state.SignOutAsync("Tu sesión venció. Inicia sesión otra vez.");
                }
                if ((int)response.StatusCode >= 500)
                    message = "La API tuvo un problema interno. Revisa la consola de FilaCero.Api.";
                throw new ApiException((int)response.StatusCode, message);
            }
            if (authenticated && (requestToken != state.SessionToken || !state.IsAuthenticated))
                throw new ApiException(401, "La sesión cambió durante la solicitud.");
            if (response.StatusCode == HttpStatusCode.NoContent && typeof(T) == typeof(RespuestaMensajeDto))
                return (T)(object)new RespuestaMensajeDto(null);
            try
            {
                return JsonSerializer.Deserialize<T>(payload, Json)
                    ?? throw new ApiException(0, "La API devolvió datos vacíos.");
            }
            catch (JsonException)
            {
                throw new ApiException(0, "La respuesta JSON no coincide con el contrato de la API.");
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new ApiException(0, "La API pública tardó demasiado en responder. Comprueba su estado en el alojamiento.");
        }
        catch (HttpRequestException)
        {
            throw new ApiException(0, "No se pudo conectar con la API pública. Revisa el dominio HTTPS y que el servicio esté disponible en internet.");
        }
    }

    public Task<SaludDto> HealthAsync() => RequestAsync<SaludDto>(HttpMethod.Get, "api/salud", authenticated: false);

    public Task<UsuarioDto> RegisterAsync(string nombre, string correo, string? telefono, string contrasena)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nombre);
        ArgumentException.ThrowIfNullOrWhiteSpace(correo);
        ArgumentException.ThrowIfNullOrWhiteSpace(contrasena);
        return RequestAsync<UsuarioDto>(HttpMethod.Post, "api/auth/registro",
            new { nombreCompleto = nombre.Trim(), correo = correo.Trim(), telefono = string.IsNullOrWhiteSpace(telefono) ? null : telefono.Trim(), contrasena }, false);
    }

    public Task<AutenticacionDto> LoginAsync(string correo, string contrasena)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(correo);
        ArgumentException.ThrowIfNullOrWhiteSpace(contrasena);
        return RequestAsync<AutenticacionDto>(HttpMethod.Post, "api/auth/login",
            new { correo = correo.Trim(), contrasena }, false);
    }

    public Task<PerfilDto> GetProfileAsync() => RequestAsync<PerfilDto>(HttpMethod.Get, "api/auth/yo");
    public Task<List<SucursalDto>> GetBranchesAsync() => RequestAsync<List<SucursalDto>>(HttpMethod.Get, "api/sucursales", authenticated: false);

    public Task<DisponibilidadDto> GetAvailabilityAsync(string sucursalId, DateTime fecha)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sucursalId);
        return RequestAsync<DisponibilidadDto>(HttpMethod.Get,
            $"api/sucursales/{Uri.EscapeDataString(sucursalId)}/disponibilidad?fecha={fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}", authenticated: false);
    }

    public Task<List<CitaDto>> GetMyAppointmentsAsync() => RequestAsync<List<CitaDto>>(HttpMethod.Get, "api/citas/mias");

    public Task<NuevaCitaDto> BookAsync(string sucursalId, DateTime fecha, string hora)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sucursalId);
        if (!IsValidTime(hora))
            throw new ArgumentException("Selecciona un horario válido.", nameof(hora));
        if (fecha.Date < DateTime.Today)
            throw new ArgumentException("Selecciona una fecha vigente.", nameof(fecha));
        return RequestAsync<NuevaCitaDto>(HttpMethod.Post, "api/citas",
            new { sucursalId, fecha = fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), hora });
    }

    internal static bool IsValidTime(string? time) =>
        TimeOnly.TryParse(time, CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    public Task<RespuestaMensajeDto> CancelAsync(Guid id)
    {
        if (id == Guid.Empty) throw new ArgumentException("Selecciona una cita válida.", nameof(id));
        return RequestAsync<RespuestaMensajeDto>(HttpMethod.Patch, $"api/citas/{id}/cancelar");
    }

    public Task<RespuestaMensajeDto> SaveTriageAsync(Guid id, TriajeRequest input)
    {
        if (id == Guid.Empty) throw new ArgumentException("Selecciona una cita válida.", nameof(id));
        ArgumentNullException.ThrowIfNull(input);
        return RequestAsync<RespuestaMensajeDto>(HttpMethod.Put, $"api/citas/{id}/triaje", input);
    }

}
