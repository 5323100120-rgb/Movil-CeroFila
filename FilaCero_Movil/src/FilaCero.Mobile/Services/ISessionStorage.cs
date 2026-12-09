namespace FilaCero.Mobile.Services;

public interface ISessionStorage
{
    Task<string?> ReadAsync(string key);
    Task WriteAsync(string key, string value);
    void Remove(string key);
    void Dispatch(Action action);
}

internal static class PatientSession
{
    internal static bool IsPatient(string? role) =>
        string.Equals(role, "usuario", StringComparison.OrdinalIgnoreCase);

    internal static bool IsValid(AutenticacionDto? session, DateTimeOffset now) =>
        session?.Usuario is { } user && user.Id != Guid.Empty && IsPatient(user.Rol) &&
        !string.IsNullOrWhiteSpace(session.Token) && session.ExpiraEn > now;
}
