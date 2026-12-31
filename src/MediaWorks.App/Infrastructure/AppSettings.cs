using System.IO;
using System.Text.Json;

namespace MediaWorks.App.Infrastructure;

/// <summary>
/// Preferências simples do app em %LOCALAPPDATA%/MediaWorks/appsettings.json
/// (dicionário chave→valor Json).
/// </summary>
public static class AppSettings
{
    private static readonly string Path_ = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MediaWorks", "appsettings.json");

    private static readonly object _lock = new();
    private static Dictionary<string, JsonElement>? _cache;

    private static Dictionary<string, JsonElement> Load()
    {
        lock (_lock)
        {
            if (_cache is not null) return _cache;
            try
            {
                if (File.Exists(Path_))
                    _cache = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(
                        File.ReadAllText(Path_)) ?? new();
                else _cache = new();
            }
            catch { _cache = new(); }
            return _cache;
        }
    }

    public static bool Get(string key, bool fallback = false)
    {
        var d = Load();
        return d.TryGetValue(key, out var v)
            && v.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? v.GetBoolean() : fallback;
    }

    public static string? Get(string key)
    {
        var d = Load();
        return d.TryGetValue(key, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() : null;
    }

    public static void Set(string key, object? value)
    {
        lock (_lock)
        {
            var d = Load();
            d[key] = JsonSerializer.SerializeToElement(value);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path_)!);
                File.WriteAllText(Path_, JsonSerializer.Serialize(d));
            }
            catch { /* não crítico */ }
        }
    }
}
