using System.Security.Cryptography;
using System.Text;

namespace DominioDeLaSierra.Domain;

/// <summary>
/// Clave de ficha. Es el SHA-256 del correo normalizado y no contiene el correo.
/// No hay columna donde guardarla: la ficha la resuelve sobre los correos distintos.
/// </summary>
public static class CustomerRouteKey
{
    public const int Length = 64;

    public static string For(string email)
    {
        var normalized = CustomerIdentityRules.NormalizeEmail(email);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized))).ToLowerInvariant();
    }

    public static bool TryRead(string? value, out string key)
    {
        key = value?.Trim().ToLowerInvariant() ?? string.Empty;
        if (key.Length != Length || key.Any(character => !Uri.IsHexDigit(character)))
        {
            key = string.Empty;
            return false;
        }

        return true;
    }
}
