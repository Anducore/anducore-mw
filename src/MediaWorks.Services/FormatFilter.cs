namespace MediaWorks.Services;

/// <summary>
/// Filtro global de formatos habilitados (Opções → Formatos): extensões
/// desmarcadas não são catalogadas nem exibidas, mesmo já catalogadas.
/// Configurado pelo app no startup e a cada mudança nas opções.
/// </summary>
public static class FormatFilter
{
    private static readonly HashSet<string> _disabled =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Extensões desabilitadas (sem ponto, minúsculas).</summary>
    public static IReadOnlyCollection<string> Disabled => _disabled;

    public static bool AnyDisabled => _disabled.Count > 0;

    /// <summary>True se a extensão está habilitada (aceita ".jpg" ou "jpg").</summary>
    public static bool IsEnabled(string? extension)
    {
        if (string.IsNullOrEmpty(extension)) return true;
        return !_disabled.Contains(extension.TrimStart('.'));
    }

    /// <summary>Substitui o conjunto de desabilitadas (aceita ".jpg" ou "jpg").</summary>
    public static void SetDisabled(IEnumerable<string> extensions)
    {
        _disabled.Clear();
        foreach (var e in extensions)
        {
            var n = e.Trim().TrimStart('.').ToLowerInvariant();
            if (n.Length > 0) _disabled.Add(n);
        }
    }

    /// <summary>Serializa para settings: "jpg,png,raw".</summary>
    public static string Serialize() => string.Join(',', _disabled.Order());

    /// <summary>Carrega de settings CSV.</summary>
    public static void Parse(string? csv)
        => SetDisabled(csv?.Split(',', StringSplitOptions.RemoveEmptyEntries) ?? []);

    /// <summary>Filtra uma lista já materializada — no-op quando nada desabilitado.</summary>
    public static List<T> Enabled<T>(List<T> items, Func<T, string?> ext)
    {
        if (_disabled.Count == 0) return items;
        return items.Where(i => IsEnabled(ext(i))).ToList();
    }
}
