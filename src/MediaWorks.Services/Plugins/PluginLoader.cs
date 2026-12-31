using System.Reflection;
using System.Runtime.Loader;
using MediaWorks.Core.Plugins;

namespace MediaWorks.Services.Plugins;

/// <summary>
/// Carrega plugins de &lt;DataDir&gt;/plugins e &lt;app&gt;/plugins: cada DLL é
/// aberta num AssemblyLoadContext próprio (dependências locais resolvidas por
/// pasta; MediaWorks.* cai no contexto default para compartilhar os tipos).
/// </summary>
public sealed class PluginLoader
{
    private readonly string _dataDir;
    private readonly Action<string> _log;

    public PluginLoader(string dataDir, Action<string>? log = null)
    {
        _dataDir = dataDir;
        _log = log ?? (_ => { });
    }

    /// <summary>Carrega todos os plugins encontrados; retorna quantos subiram.</summary>
    public int LoadAll()
    {
        var dirs = new[]
        {
            Path.Combine(_dataDir, "plugins"),
            Path.Combine(AppContext.BaseDirectory, "plugins"),
        };
        var count = 0;
        foreach (var dir in dirs.Distinct())
        {
            if (!Directory.Exists(dir)) continue;
            foreach (var dll in Directory.EnumerateFiles(dir, "*.dll",
                SearchOption.AllDirectories))
            {
                try { count += LoadAssembly(dll); }
                catch (Exception ex) { _log($"[plugin] {dll}: {ex.Message}"); }
            }
        }
        return count;
    }

    private int LoadAssembly(string dll)
    {
        var dir = Path.GetDirectoryName(dll)!;
        var alc = new AssemblyLoadContext(
            $"mw-plugin-{Path.GetFileNameWithoutExtension(dll)}");
        alc.Resolving += (ctx, name) =>
        {
            // MediaWorks.* deve vir do contexto default (mesmo tipo = mesma identidade)
            if (name.Name?.StartsWith("MediaWorks") == true) return null;
            var local = Path.Combine(dir, name.Name + ".dll");
            return File.Exists(local) ? ctx.LoadFromAssemblyPath(local) : null;
        };

        var asm = alc.LoadFromAssemblyPath(dll);
        var loaded = 0;
        foreach (var type in asm.GetExportedTypes())
        {
            if (!typeof(IMediaWorksPlugin).IsAssignableFrom(type) ||
                type.IsAbstract || type.GetConstructor(Type.EmptyTypes) is null)
                continue;
            try
            {
                var plugin = (IMediaWorksPlugin)Activator.CreateInstance(type)!;
                plugin.Initialize(new PluginHost(_dataDir, plugin.Id, _log));
                PluginRegistry.AddPlugin(
                    new LoadedPlugin(plugin.Id, plugin.Name, plugin.Version, dll));
                loaded++;
            }
            catch (Exception ex)
            {
                _log($"[plugin] {type.FullName}: {ex.Message}");
            }
        }
        return loaded;
    }
}

/// <summary>Implementação do host exposta aos plugins.</summary>
internal sealed class PluginHost : IPluginHost
{
    private readonly Action<string> _log;

    public PluginHost(string dataDir, string pluginId, Action<string> log)
    {
        PluginDataDir = Path.Combine(dataDir, "plugins-data", Sanitize(pluginId));
        Directory.CreateDirectory(PluginDataDir);
        _log = log;
    }

    public string PluginDataDir { get; }

    public void RegisterThumbnailRenderer(IPluginThumbnailRenderer renderer)
        => PluginRegistry.AddRenderer(renderer);

    public void RegisterBatchStep(IPluginBatchStep step)
    {
        if (!PluginRegistry.AddStep(step))
            _log($"[plugin] passo '{step.Op}' ignorado (nome inválido ou reservado)");
    }

    public void Log(string message) => _log(message);

    private static string Sanitize(string id)
    {
        var chars = id.Select(c =>
            char.IsLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '_').ToArray();
        return new string(chars);
    }
}
