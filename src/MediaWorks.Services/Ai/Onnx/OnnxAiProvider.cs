using MediaWorks.Core.AI;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using SkiaSharp;

namespace MediaWorks.Services.Ai.Onnx;

/// <summary>
/// Provider de IA local via ONNX Runtime — modelo CLIP-style (ex.: ViT-B/32)
/// exportado como image_encoder.onnx + text_encoder.onnx + vocab.json + merges.txt
/// em um diretório configurado pelo usuário. 100% local — nenhuma imagem sai da máquina.
/// Zero-shot: tags e NSFW por similaridade cosseno imagem×texto.
/// </summary>
public sealed class OnnxAiProvider : IAiProvider, IDisposable
{
    private const int ImageSize = 224;
    private static readonly float[] Mean = [0.48145466f, 0.4578275f, 0.4082107f];
    private static readonly float[] Std = [0.26862954f, 0.26130258f, 0.27577711f];

    private readonly string _dir;
    private readonly object _gate = new();
    private InferenceSession? _image, _text;
    private ClipTokenizer? _tokenizer;
    private YuNetFaceDetector? _faces;
    private bool _facesTried;
    private bool _failed;

    /// <summary>Tags zero-shot em inglês (CLIP entende melhor em inglês).</summary>
    private static readonly string[] DefaultTags =
    [
        "person","people","portrait","face","group of people","child","woman","man",
        "landscape","mountain","beach","ocean","lake","river","forest","tree","flower",
        "sunset","sunrise","sky","clouds","night","city","street","building","architecture",
        "car","vehicle","bicycle","airplane","boat","train","road",
        "cat","dog","bird","horse","animal","wildlife","insect","fish",
        "food","drink","meal","fruit","coffee","cake",
        "indoor","outdoor","room","kitchen","office",
        "document","screenshot","text","diagram","chart","logo","drawing","cartoon","art",
        "sports","soccer","music","concert","party","wedding","travel","snow","rain",
    ];

    public OnnxAiProvider(string modelDir) => _dir = modelDir;

    public string Name => "Modelo local ONNX (CLIP)";

    public Task<bool> IsAvailableAsync(CancellationToken ct = default)
        => Task.FromResult(TryLoad());

    private bool TryLoad()
    {
        if (_failed) return false;
        lock (_gate)
        {
            if (_image is not null && _text is not null && _tokenizer is not null)
                return true;
            try
            {
                // aceita os nomes comuns de export CLIP (image/text_encoder,
                // vision/text_model, variantes quantizadas, model.onnx fundido)
                var img = FindModel("image_encoder", "vision_model");
                var txt = FindModel("text_encoder", "text_model");
                if (img is null || txt is null) { _failed = true; return false; }
                _image ??= new InferenceSession(img);
                _text ??= new InferenceSession(txt);
                _tokenizer ??= ClipTokenizer.FromDirectory(_dir);
                return true;
            }
            catch { _failed = true; return false; }
        }
    }

    private string? FindModel(params string[] bases)
    {
        foreach (var b in bases)
        {
            var exact = Path.Combine(_dir, b + ".onnx");
            if (File.Exists(exact)) return exact;
            var variant = Directory.EnumerateFiles(_dir, b + "*.onnx").FirstOrDefault();
            if (variant is not null) return variant;
        }
        return null;
    }

    public async Task<float[]?> EmbedImageAsync(byte[] imageBytes, CancellationToken ct = default)
    {
        if (!TryLoad()) return null;
        return await Task.Run(() =>
        {
            using var bmp = SKBitmap.Decode(imageBytes);
            if (bmp is null) return null;
            var tensor = Preprocess(bmp);
            var input = _image!.InputMetadata.Keys.First();
            using var results = _image.Run([NamedOnnxValue.CreateFromTensor(input, tensor)]);
            return VectorMath.NormalizeL2(results.First().AsTensor<float>().ToArray());
        }, ct);
    }

    public async Task<float[]?> EmbedTextAsync(string text, CancellationToken ct = default)
    {
        if (!TryLoad()) return null;
        return await Task.Run(() =>
        {
            var ids = _tokenizer!.Encode(text);
            var inputs = new List<NamedOnnxValue>();
            foreach (var (name, meta) in _text!.InputMetadata)
            {
                if (meta.ElementType != typeof(long) && meta.ElementType != typeof(int))
                    continue;
                var n = meta.Dimensions.Length > 1 && meta.Dimensions[1] > 0
                    ? meta.Dimensions[1] : ids.Length;
                var data = name.Contains("mask", StringComparison.OrdinalIgnoreCase)
                    ? Enumerable.Repeat(1L, n).ToArray()
                    : ids.Select(i => (long)i).Concat(Enumerable.Repeat(0L, Math.Max(0, n - ids.Length)))
                        .Take(n).ToArray();
                inputs.Add(NamedOnnxValue.CreateFromTensor(name,
                    new DenseTensor<long>(data, [1, n])));
            }
            using var results = _text.Run(inputs);
            return VectorMath.NormalizeL2(results.First().AsTensor<float>().ToArray());
        }, ct);
    }

    public async Task<IReadOnlyList<string>> SuggestTagsAsync(
        byte[] imageBytes, int maxTags = 10, CancellationToken ct = default)
    {
        var img = await EmbedImageAsync(imageBytes, ct);
        if (img is null) return [];
        var scores = new List<(string tag, float s)>(DefaultTags.Length);
        foreach (var tag in DefaultTags)
        {
            var t = await EmbedTextAsync($"a photo of {tag}", ct);
            if (t is not null) scores.Add((tag, VectorMath.Cosine(img, t)));
        }
        // softmax de cossenos — tags com prob alta relativa vencem
        return scores
            .Where(x => x.s > 0.20f) // limiar cosseno típico CLIP
            .OrderByDescending(x => x.s)
            .Take(maxTags)
            .Select(x => x.tag)
            .ToList();
    }

    /// <summary>Detector de faces YuNet — carregado sob demanda (arquivo opcional no dir).</summary>
    private YuNetFaceDetector? TryLoadFaces()
    {
        if (_facesTried) return _faces;
        lock (_gate)
        {
            if (_facesTried) return _faces;
            _facesTried = true;
            try
            {
                var path = FindModel("face_detection", "yunet", "face");
                _faces = path is null ? null : new YuNetFaceDetector(path);
            }
            catch { _faces = null; }
            return _faces;
        }
    }

    public Task<IReadOnlyList<FaceBox>> DetectFacesAsync(
        byte[] imageBytes, CancellationToken ct = default)
    {
        var det = TryLoadFaces();
        if (det is null) return Task.FromResult<IReadOnlyList<FaceBox>>([]);
        return Task.Run<IReadOnlyList<FaceBox>>(() => det.Detect(imageBytes), ct);
    }

    public async Task<double> NsfwScoreAsync(byte[] imageBytes, CancellationToken ct = default)
    {
        var img = await EmbedImageAsync(imageBytes, ct);
        if (img is null) return 0;
        var nsfw = await EmbedTextAsync("a photo containing explicit nudity or sexual content", ct);
        var safe = await EmbedTextAsync("a normal safe for work photo", ct);
        if (nsfw is null || safe is null) return 0;
        var a = Math.Exp(VectorMath.Cosine(img, nsfw) * 100);
        var b = Math.Exp(VectorMath.Cosine(img, safe) * 100);
        return a / (a + b);
    }

    /// <summary>Decode → crop central quadrado → 224×224 → tensor NCHW normalizado.</summary>
    private static Tensor<float> Preprocess(SKBitmap bmp)
    {
        var side = Math.Min(bmp.Width, bmp.Height);
        var crop = new SKRectI((bmp.Width - side) / 2, (bmp.Height - side) / 2,
            (bmp.Width + side) / 2, (bmp.Height + side) / 2);
        using var cropped = new SKBitmap(side, side);
        bmp.ExtractSubset(cropped, crop);
        using var resized = cropped.Resize(
            new SKImageInfo(ImageSize, ImageSize), SKSamplingOptions.Default);

        var data = new float[3 * ImageSize * ImageSize];
        for (var y = 0; y < ImageSize; y++)
            for (var x = 0; x < ImageSize; x++)
            {
                var p = resized.GetPixel(x, y);
                var i = y * ImageSize + x;
                data[i] = (p.Red / 255f - Mean[0]) / Std[0];
                data[ImageSize * ImageSize + i] = (p.Green / 255f - Mean[1]) / Std[1];
                data[2 * ImageSize * ImageSize + i] = (p.Blue / 255f - Mean[2]) / Std[2];
            }
        return new DenseTensor<float>(data, [1, 3, ImageSize, ImageSize]);
    }


    public void Dispose()
    {
        _image?.Dispose();
        _text?.Dispose();
        _faces?.Dispose();
    }
}
