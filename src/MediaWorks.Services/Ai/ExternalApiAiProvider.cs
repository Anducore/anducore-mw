using System.Net.Http.Json;
using System.Text.Json;
using MediaWorks.Core.AI;

namespace MediaWorks.Services.Ai;

/// <summary>
/// Provider de IA via API externa compatível com OpenAI
/// (chat completions com visão + embeddings de texto):
/// OpenAI, Azure OpenAI, LM Studio, Ollama (modo /v1), llama.cpp server etc.
/// Imagens são enviadas como data-URI base64 — exige consentimento do usuário
/// (provider desligado por padrão).
/// </summary>
public sealed class ExternalApiAiProvider : IAiProvider, IDisposable
{
    private readonly HttpClient _http;
    private readonly string _model;
    private readonly string? _embedModel;

    public ExternalApiAiProvider(string endpoint, string? apiKey,
        string? model, string? embedModel = null)
    {
        Endpoint = endpoint.TrimEnd('/');
        _model = string.IsNullOrWhiteSpace(model) ? "gpt-4o-mini" : model;
        _embedModel = string.IsNullOrWhiteSpace(embedModel) ? _model : embedModel;
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(120) };
        _http.BaseAddress = new Uri(Endpoint + "/");
        if (!string.IsNullOrEmpty(apiKey))
            _http.DefaultRequestHeaders.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", apiKey);
    }

    public string Endpoint { get; }
    public string Name => $"API externa ({new Uri(Endpoint).Host} · {_model})";

    public async Task<bool> IsAvailableAsync(CancellationToken ct = default)
    {
        try
        {
            using var resp = await _http.GetAsync("models", ct);
            return resp.IsSuccessStatusCode;
        }
        catch
        {
            // /models nem sempre existe — tenta um ping mínimo de chat
            try
            {
                using var resp = await _http.PostAsJsonAsync("chat/completions", new
                {
                    model = _model,
                    messages = new[] { new { role = "user", content = "ping" } },
                    max_tokens = 1
                }, ct);
                return resp.IsSuccessStatusCode;
            }
            catch { return false; }
        }
    }

    public async Task<IReadOnlyList<string>> SuggestTagsAsync(
        byte[] imageBytes, int maxTags = 10, CancellationToken ct = default)
    {
        var text = await ChatWithImageAsync(imageBytes,
            $"List up to {maxTags} short lowercase keywords describing this image "
            + "(objects, scene, style, colors). Reply with ONLY a comma-separated "
            + "list, no numbering, no explanations.", ct);
        return text.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(t => t.Trim().Trim('.'))
            .Where(t => t.Length is >= 2 and <= 40)
            .Take(maxTags).ToList();
    }

    public Task<float[]?> EmbedImageAsync(byte[] imageBytes, CancellationToken ct = default)
        // APIs de chat não expõem embedding de imagem; busca semântica cruzada
        // usa EmbedText contra embeddings locais quando disponíveis.
        => Task.FromResult<float[]?>(null);

    public async Task<float[]?> EmbedTextAsync(string text, CancellationToken ct = default)
    {
        try
        {
            using var resp = await _http.PostAsJsonAsync("embeddings", new
            { model = _embedModel, input = text }, ct);
            if (!resp.IsSuccessStatusCode) return null;
            var doc = await resp.Content.ReadFromJsonAsync<JsonElement>(ct);
            var arr = doc.GetProperty("data")[0].GetProperty("embedding");
            return arr.EnumerateArray().Select(e => e.GetSingle()).ToArray();
        }
        catch { return null; }
    }

    public async Task<double> NsfwScoreAsync(byte[] imageBytes, CancellationToken ct = default)
    {
        try
        {
            var text = await ChatWithImageAsync(imageBytes,
                "Rate how likely this image is NSFW/adult/explicit on a scale "
                + "from 0.0 (completely safe) to 1.0 (explicit). "
                + "Reply with ONLY the number.", ct);
            return double.TryParse(text.Trim(),
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,
                out var s) ? Math.Clamp(s, 0, 1) : 0;
        }
        catch { return 0; }
    }

    private async Task<string> ChatWithImageAsync(
        byte[] imageBytes, string prompt, CancellationToken ct)
    {
        var b64 = Convert.ToBase64String(imageBytes);
        var mime = imageBytes.Length > 3 && imageBytes[0] == 0x89 ? "image/png" : "image/jpeg";
        var payload = new
        {
            model = _model,
            messages = new[]
            {
                new
                {
                    role = "user",
                    content = new object[]
                    {
                        new { type = "text", text = prompt },
                        new { type = "image_url",
                              image_url = new { url = $"data:{mime};base64,{b64}" } }
                    }
                }
            },
            max_tokens = 300
        };
        using var resp = await _http.PostAsJsonAsync("chat/completions", payload, ct);
        resp.EnsureSuccessStatusCode();
        var doc = await resp.Content.ReadFromJsonAsync<JsonElement>(ct);
        return doc.GetProperty("choices")[0]
            .GetProperty("message").GetProperty("content").GetString() ?? "";
    }

    public void Dispose() => _http.Dispose();
}
