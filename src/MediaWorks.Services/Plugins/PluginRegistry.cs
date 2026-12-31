using System.Runtime.Loader;
using MediaWorks.Core.Plugins;

namespace MediaWorks.Services.Plugins;

/// <summary>Plugin carregado com sucesso (para exibição/diagnóstico).</summary>
public sealed record LoadedPlugin(string Id, string Name, string Version, string AssemblyPath);

/// <summary>
/// Registro global de extensões fornecidas por plugins: renderers de thumbnail
/// e passos de batch. Populado por <see cref="PluginLoader"/> na inicialização.
/// </summary>
public static class PluginRegistry
{
    private static readonly object _lock = new();
    private static readonly List<IPluginThumbnailRenderer> _renderers = [];
    private static readonly Dictionary<string, IPluginBatchStep> _steps =
        new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<LoadedPlugin> _plugins = [];

    public static IReadOnlyList<LoadedPlugin> Plugins
    {
        get { lock (_lock) return _plugins.ToArray(); }
    }

    public static IReadOnlyList<IPluginThumbnailRenderer> ThumbnailRenderers
    {
        get { lock (_lock) return _renderers.ToArray(); }
    }

    /// <summary>Passos nativos do BatchEngine — plugins não podem sobrescrevê-los.</summary>
    private static readonly HashSet<string> NativeOps = new(StringComparer.OrdinalIgnoreCase)
    { "rotate", "filter", "watermark", "crop", "convert", "resize",
      "rename", "rating", "flag", "label", "keyword", "set" };

    internal static void AddRenderer(IPluginThumbnailRenderer r)
    { lock (_lock) _renderers.Add(r); }

    internal static bool AddStep(IPluginBatchStep s)
    {
        if (string.IsNullOrWhiteSpace(s.Op) || NativeOps.Contains(s.Op)) return false;
        lock (_lock) return _steps.TryAdd(s.Op, s);
    }

    internal static void AddPlugin(LoadedPlugin p)
    { lock (_lock) _plugins.Add(p); }

    /// <summary>Resolve um passo de batch fornecido por plugin (null se não existir).</summary>
    public static IPluginBatchStep? FindStep(string op)
    {
        lock (_lock) return _steps.GetValueOrDefault(op);
    }

    /// <summary>Renderer que cobre extensão/kind (null se nenhum plugin cobre).</summary>
    public static IPluginThumbnailRenderer? FindRenderer(string extension, Core.Entities.FileKind kind)
    {
        foreach (var r in ThumbnailRenderers)
            try { if (r.CanHandle(extension, kind)) return r; } catch { }
        return null;
    }

    /// <summary>Limpa o registro (testes).</summary>
    public static void Reset()
    {
        lock (_lock) { _renderers.Clear(); _steps.Clear(); _plugins.Clear(); }
    }
}
