using System.Text.Json.Serialization;

namespace FilaCero.Mobile.Services;

// Contratos de FilaCero-Api/FilaCero.Api (ASP.NET Core + PostgreSQL).
// System.Text.Json usa camelCase para los nombres C# de la API.
public sealed record UsuarioDto(Guid Id, string NombreCompleto, string Correo, string Rol);
public sealed record PerfilDto(Guid Id, string Nombre, string Correo, string Rol);
public sealed record AutenticacionDto(string Token, DateTimeOffset ExpiraEn, UsuarioDto Usuario);
public sealed record SucursalDto(string Id, string Nombre, string Ubicacion, string? Descripcion);
public sealed record DisponibilidadDto(string SucursalId, string Fecha, List<string> Horarios);
public sealed record RespuestaMensajeDto(string? Mensaje);
public sealed record NuevaCitaDto(Guid Id, string? Mensaje, bool? CorreoAceptado = null);
public sealed record SaludDto(string? Mensaje, string? Estado, string? Aplicacion, string? Version);

public sealed record TriajeDto(
    bool DolorPecho, bool DificultadRespiratoria, bool Inconsciente,
    bool Fiebre, bool DolorIntenso, bool Mareo,
    int? PresionSistolica, int? PresionDiastolica, string? Descripcion,
    string? Nivel, string? Color, string? Titulo, string? Mensaje, bool Revisado);

public sealed record TriajeRequest(
    bool DolorPecho, bool DificultadRespiratoria, bool Inconsciente,
    bool Fiebre, bool DolorIntenso, bool Mareo,
    int? PresionSistolica, int? PresionDiastolica, string? Descripcion);

public sealed record CitaDto(
    Guid Id, string SucursalId, string SucursalNombre,
    string Fecha, string Hora, string EstadoRegistro,
    DateTimeOffset CreadaEn, TriajeDto? Triaje)
{
    [JsonIgnore] public string Folio => $"FC-{Id.ToString("N")[..8].ToUpperInvariant()}";
    [JsonIgnore] public string HoraCorta => Hora is { Length: >= 5 } ? Hora[..5] : Hora ?? "";
    [JsonIgnore] public string FechaBonita => DateTime.TryParse(Fecha, out var dt) ? dt.ToString("dd/MM/yyyy") : Fecha;
    [JsonIgnore] public bool EstaVigente => DateTime.TryParse($"{Fecha}T{Hora}",
        System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var fechaHora)
        && new DateTimeOffset(fechaHora, TimeSpan.FromHours(-7)) >= DateTimeOffset.UtcNow;
    [JsonIgnore] public bool IsCancelled => string.Equals(EstadoRegistro, "Cancelada", StringComparison.OrdinalIgnoreCase);
    [JsonIgnore] public bool IsUnavailable => string.Equals(EstadoRegistro, "Eliminada", StringComparison.OrdinalIgnoreCase);
    [JsonIgnore] public bool SePuedeCancelar => string.Equals(EstadoRegistro, "Agendada", StringComparison.OrdinalIgnoreCase) && EstaVigente;
    [JsonIgnore] public bool EsActiva => string.Equals(EstadoRegistro, "EnProceso", StringComparison.OrdinalIgnoreCase) || SePuedeCancelar;
}
