using System.Text;
using System.Text.RegularExpressions;

namespace FilaCero.Mobile.Services;

internal static class AuthFormRules
{
    internal static string? Email(string? value)
    {
        var email = value?.Trim() ?? "";
        return email.Length <= 150 && Regex.IsMatch(email, @"^[^\s@]+@[^\s@.]+(?:\.[^\s@.]+)+$")
            ? null : "Escribe un correo electrónico válido (máximo 150 caracteres).";
    }

    internal static string? Name(string? value)
    {
        var name = value?.Trim() ?? "";
        return name.Length is >= 3 and <= 100 && Regex.IsMatch(name, @"^[\p{L}\p{M}]+(?:[ '\-’][\p{L}\p{M}]+)*$")
            ? null : "Escribe tu nombre completo, sin números ni símbolos no válidos.";
    }

    internal static string? Phone(string? value) => string.IsNullOrWhiteSpace(value) ||
        Regex.IsMatch(value.Trim(), @"^[0-9]{10}$") ? null : "El teléfono debe tener exactamente 10 dígitos.";

    internal static string? Password(string? password, bool register)
    {
        if (string.IsNullOrWhiteSpace(password)) return "Escribe tu contraseña.";
        if (register && (password.Length < 8 || Encoding.UTF8.GetByteCount(password) > 72 ||
            !password.Any(char.IsLetter) || !password.Any(char.IsDigit)))
            return "Usa al menos 8 caracteres, una letra y un número (máximo 72 bytes).";
        return null;
    }

    internal static string? Confirmation(string? password, string? confirmation) =>
        !string.IsNullOrEmpty(confirmation) && password == confirmation ? null : "Las contraseñas deben coincidir.";
}
