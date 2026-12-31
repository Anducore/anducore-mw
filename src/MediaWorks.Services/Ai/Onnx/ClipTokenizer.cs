using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MediaWorks.Services.Ai.Onnx;

/// <summary>
/// Tokenizer byte-level BPE compatível com CLIP (OpenAI/HF).
/// Carrega vocab.json + merges.txt no layout padrão de export CLIP.
/// Contexto fixo de 77 tokens com SOT=49406 / EOT=49407 (padrão ViT-B/32).
/// </summary>
public sealed partial class ClipTokenizer
{
    private const int Sot = 49406, Eot = 49407;
    private readonly Dictionary<string, int> _vocab;
    private readonly Dictionary<(string, string), int> _merges;
    private readonly Dictionary<byte, char> _byteToChar;

    public ClipTokenizer(string vocabPath, string mergesPath)
    {
        _vocab = JsonSerializer
            .Deserialize<Dictionary<string, int>>(File.ReadAllText(vocabPath))!;
        _merges = File.ReadLines(mergesPath)
            .Skip(1) // "#version: 0.2"
            .Where(l => l.Length > 0)
            .Select((l, i) => (l.Split(' '), i))
            .ToDictionary(x => (x.Item1[0], x.Item1[1]), x => x.i);
        _byteToChar = BuildByteToChar();
    }

    public static ClipTokenizer FromDirectory(string dir)
        => new(Path.Combine(dir, "vocab.json"), Path.Combine(dir, "merges.txt"));

    /// <summary>Tokeniza texto → ids com SOT/EOT, preenchido/truncado a maxTokens.</summary>
    public int[] Encode(string text, int maxTokens = 77)
    {
        text = text.Trim().ToLowerInvariant();
        var ids = new List<int> { Sot };
        foreach (Match m in WordRegex().Matches(text))
        {
            var word = string.Concat(
                Encoding.UTF8.GetBytes(m.Value).Select(b => _byteToChar[b]));
            foreach (var tok in Bpe(word))
                if (_vocab.TryGetValue(tok, out var id))
                    ids.Add(id);
            if (ids.Count >= maxTokens - 1) break;
        }
        if (ids.Count >= maxTokens) ids.RemoveRange(maxTokens - 1, ids.Count - maxTokens + 1);
        ids.Add(Eot);
        while (ids.Count < maxTokens) ids.Add(0); // pad
        return ids.ToArray();
    }

    /// <summary>BPE byte-level: aplica os pares de merge em ordem de rank.</summary>
    private List<string> Bpe(string word)
    {
        if (word.Length == 1) return [word];
        // CLIP/GPT-2: último caractere recebe sufixo "</w>"
        var tokens = word[..^1].Select(c => c.ToString()).ToList();
        tokens.Add(word[^1] + "</w>");
        while (tokens.Count > 1)
        {
            (string, string)? best = null;
            var bestRank = int.MaxValue;
            for (var i = 0; i < tokens.Count - 1; i++)
                if (_merges.TryGetValue((tokens[i], tokens[i + 1]), out var r) && r < bestRank)
                { best = (tokens[i], tokens[i + 1]); bestRank = r; }
            if (best is null) break;
            var merged = new List<string>(tokens.Count);
            for (var i = 0; i < tokens.Count; i++)
            {
                if (i < tokens.Count - 1 && tokens[i] == best.Value.Item1
                    && tokens[i + 1] == best.Value.Item2)
                { merged.Add(tokens[i] + tokens[i + 1]); i++; }
                else merged.Add(tokens[i]);
            }
            tokens = merged;
        }
        return tokens;
    }

    /// <summary>bytes_to_unicode() do CLIP: bytes imprimíveis mapeiam a si,
    /// os demais para U+0100+n (evita espaços/controle no vocabulário).</summary>
    private static Dictionary<byte, char> BuildByteToChar()
    {
        var bs = Enumerable.Range('!', '~' - '!' + 1)
            .Concat(Enumerable.Range(0xA1, 0xAC - 0xA1 + 1))
            .Concat(Enumerable.Range(0xAE, 0xFF - 0xAE + 1)).ToHashSet();
        var map = new Dictionary<byte, char>();
        var n = 0;
        for (var b = 0; b < 256; b++)
        {
            if (bs.Contains(b)) map[(byte)b] = (char)b;
            else map[(byte)b] = (char)(0x100 + n++);
        }
        return map;
    }

    // regex do GPT-2/CLIP simple_tokenizer
    [GeneratedRegex(
        @"'s|'t|'re|'ve|'m|'ll|'d| ?\p{L}+| ?\p{N}+| ?[^\s\p{L}\p{N}]+|\s+(?!\S)|\s+",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WordRegex();
}
