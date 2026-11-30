namespace FilaCero.Mobile.Services;

/// <summary>La app solo usa una API pública HTTPS, nunca direcciones de la PC.</summary>
public static partial class ApiConfiguration
{
    public static string ResolveBaseUrl()
    {
        var input = GetCompiledApiUrl();
        if (string.IsNullOrWhiteSpace(input)) return "";
        if (!Uri.TryCreate(input.Trim().TrimEnd('/'), UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || uri.UserInfo.Length != 0 ||
            uri.Query.Length != 0 || uri.Fragment.Length != 0 || uri.AbsolutePath != "/")
            throw new InvalidOperationException("La URL pública de FilaCero.Api debe ser HTTPS, sin ruta ni credenciales.");
        return uri.GetLeftPart(UriPartial.Authority);
    }

    // Valor editable antes de compilar: NO pongas localhost, IP privada ni dominio de la PWA.
    private static string GetCompiledApiUrl() => ProductionApiUrl;
    public const string ProductionApiUrl =
    "https://filacero-api-production.up.railway.app";
}
