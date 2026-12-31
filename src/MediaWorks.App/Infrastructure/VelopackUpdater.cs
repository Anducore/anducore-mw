using Velopack;
using Velopack.Sources;

namespace MediaWorks.App.Infrastructure;

/// <summary>
/// Download/aplicação de atualização via Velopack quando o app foi instalado
/// pelo instalador próprio (Setup.exe). Dev builds/zip não são "instalados".
/// </summary>
public static class VelopackUpdater
{
    /// <summary>
    /// Tenta baixar e aplicar a atualização via Velopack (reinicia o app).
    /// Retorna false quando o app não está instalado via Velopack.
    /// </summary>
    public static async Task<bool> TryApplyAsync(bool prerelease = false)
    {
        try
        {
            var mgr = new UpdateManager(
                new GithubSource("https://github.com/Superard/anducore-mw",
                    accessToken: null, prerelease));
            if (!mgr.IsInstalled) return false;
            var update = await mgr.CheckForUpdatesAsync();
            if (update is null) return false;
            await mgr.DownloadUpdatesAsync(update);
            mgr.ApplyUpdatesAndRestart(update);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
