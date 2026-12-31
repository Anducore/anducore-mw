using System.Runtime.InteropServices;

namespace MediaWorks.Services.Acquisition;

/// <summary>
/// Aquisição de imagem via WIA (Windows Image Acquisition) — scanners e câmeras
/// TWAIN-compatíveis expostos como dispositivos WIA. COM exige thread STA.
/// </summary>
public static class ScannerService
{
    /// <summary>JPEG — format ID do WIA.</summary>
    private const string WiaFormatJpeg = "{B96B3CAE-0728-11D3-9D7B-0000F81EF32E}";
    /// <summary>Código COM retornado pelo WIA quando o usuário cancela.</summary>
    private const int WiaCancelled = unchecked((int)0x80210064);

    /// <summary>Há algum dispositivo WIA presente no sistema?</summary>
    public static bool IsAvailable
    {
        get
        {
            var ok = RunSta(() =>
            {
                var type = Type.GetTypeFromProgID("WIA.DeviceManager");
                if (type is null) return false;
                dynamic mgr = Activator.CreateInstance(type)!;
                try { return mgr.DeviceInfos.Count > 0; }
                catch { return false; }
            });
            return ok ?? false;
        }
    }

    /// <summary>
    /// Abre o diálogo nativo de aquisição e salva a imagem em <paramref name="targetDir"/>.
    /// Retorna o caminho do arquivo ou null se cancelado/indisponível.
    /// </summary>
    public static Task<string?> AcquireAsync(string targetDir, CancellationToken ct = default)
    {
        var result = RunSta<string?>(() =>
        {
            var type = Type.GetTypeFromProgID("WIA.CommonDialog")
                       ?? throw new InvalidOperationException("WIA não disponível neste sistema.");
            dynamic dlg = Activator.CreateInstance(type)!;
            try
            {
                // DeviceType=1 (qualquer), Intent=0, Bias=0 (qualidade máx.), formato JPEG
                dynamic? image = dlg.ShowAcquireImage(1, 0, 0, WiaFormatJpeg,
                    null, null, null, null);
                if (image is null) return null;
                var path = Path.Combine(targetDir,
                    $"scan_{DateTime.Now:yyyyMMdd_HHmmss}.jpg");
                image.SaveFile(path);
                return path;
            }
            catch (COMException ex) when (ex.ErrorCode == WiaCancelled)
            {
                return null;
            }
        });
        return Task.FromResult(result);
    }

    /// <summary>Executa <paramref name="work"/> em thread STA dedicada (requisito do WIA).</summary>
    private static T? RunSta<T>(Func<T?> work)
    {
        T? result = default;
        Exception? error = null;
        var t = new Thread(() =>
        {
            try { result = work(); }
            catch (Exception ex) { error = ex; }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.IsBackground = true;
        t.Start();
        t.Join();
        if (error is not null) throw error;
        return result;
    }
}
