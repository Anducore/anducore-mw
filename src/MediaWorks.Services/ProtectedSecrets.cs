using System.Security.Cryptography;
using System.Text;

namespace MediaWorks.Services;

/// <summary>
/// Segredos genéricos (chaves de API etc.) protegidos por DPAPI do usuário —
/// armazenados como base64 em settings, nunca em texto claro.
/// </summary>
public static class ProtectedSecrets
{
    public static string Seal(string plain)
    {
        var bytes = Encoding.UTF8.GetBytes(plain);
        var enc = OperatingSystem.IsWindows()
            ? ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser)
            : bytes;
        return Convert.ToBase64String(enc);
    }

    public static string? Unseal(string? sealedBase64)
    {
        if (string.IsNullOrEmpty(sealedBase64)) return null;
        try
        {
            var enc = Convert.FromBase64String(sealedBase64);
            var bytes = OperatingSystem.IsWindows()
                ? ProtectedData.Unprotect(enc, null, DataProtectionScope.CurrentUser)
                : enc;
            return Encoding.UTF8.GetString(bytes);
        }
        catch { return null; }
    }
}
