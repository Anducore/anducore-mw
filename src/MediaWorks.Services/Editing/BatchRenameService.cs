using System.Text;

namespace MediaWorks.Services.Editing;

/// <summary>
/// Renomeação em lote com padrão estilo ThumbsPlus:
/// <c>*</c> = nome original (sem extensão), <c>#</c> = dígito de sequência
/// (### → 001, 002…), <c>*.*</c> ou sem ponto mantém a extensão original.
/// </summary>
public static class BatchRenameService
{
    /// <summary>Gera o novo nome para um arquivo dado o padrão e o índice da sequência.</summary>
    public static string Apply(string pattern, string originalName, int index, int startAt = 1)
    {
        var ext = Path.GetExtension(originalName);
        var baseName = Path.GetFileNameWithoutExtension(originalName);
        var p = pattern.Trim();
        if (p.Length == 0) return originalName;

        // extensão do padrão: se não houver ponto, mantém a do original
        string? patternExt = null;
        var dot = p.LastIndexOf('.');
        if (dot >= 0)
        {
            patternExt = p[dot..];
            p = p[..dot];
            if (patternExt is ".*") patternExt = ext;
        }

        var sb = new StringBuilder(p.Length + 8);
        for (var i = 0; i < p.Length; i++)
        {
            if (p[i] == '*')
                sb.Append(baseName);
            else if (p[i] == '#')
            {
                var j = i;
                while (j < p.Length && p[j] == '#') j++;
                sb.Append((index + startAt).ToString().PadLeft(j - i, '0'));
                i = j - 1;
            }
            else sb.Append(p[i]);
        }
        return sb.ToString() + (patternExt ?? ext);
    }

    /// <summary>Pré-visualiza os primeiros N resultados do padrão.</summary>
    public static IEnumerable<(string Old, string New)> Preview(
        IEnumerable<string> names, string pattern, int startAt = 1, int take = 5)
        => names.Select((n, i) => (n, Apply(pattern, n, i, startAt))).Take(take);
}
