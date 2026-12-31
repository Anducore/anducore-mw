using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MediaWorks.Services;

/// <summary>
/// Credenciais de volumes remotos (FTP/SFTP) persistidas no catálogo
/// (CatalogVolume.CredentialRef) com a senha protegida via DPAPI do usuário.
/// </summary>
public static class RemoteCredentials
{
    public sealed record Spec(string Proto, string Host, int Port,
        string User, string Password, bool Ssl);

    /// <summary>Serializa spec → JSON com senha DPAPI (base64).</summary>
    public static string Pack(Spec s)
    {
        var enc = OperatingSystem.IsWindows()
            ? Convert.ToBase64String(ProtectedData.Protect(
                Encoding.UTF8.GetBytes(s.Password), null, DataProtectionScope.CurrentUser))
            : Convert.ToBase64String(Encoding.UTF8.GetBytes(s.Password));
        return JsonSerializer.Serialize(new
        { s.Proto, s.Host, s.Port, s.User, pass = enc, s.Ssl });
    }

    /// <summary>Lê o CredentialRef de um volume → spec (null se inválido/local).</summary>
    public static Spec? Unpack(string? credentialRef)
    {
        if (string.IsNullOrEmpty(credentialRef)) return null;
        try
        {
            var d = JsonDocument.Parse(credentialRef).RootElement;
            var enc = d.GetProperty("pass").GetString()!;
            var pass = OperatingSystem.IsWindows()
                ? Encoding.UTF8.GetString(ProtectedData.Unprotect(
                    Convert.FromBase64String(enc), null, DataProtectionScope.CurrentUser))
                : Encoding.UTF8.GetString(Convert.FromBase64String(enc));
            return new Spec(
                d.GetProperty("Proto").GetString()!,
                d.GetProperty("Host").GetString()!,
                d.GetProperty("Port").GetInt32(),
                d.GetProperty("User").GetString()!,
                pass,
                d.TryGetProperty("Ssl", out var ssl) && ssl.GetBoolean());
        }
        catch { return null; }
    }
}
