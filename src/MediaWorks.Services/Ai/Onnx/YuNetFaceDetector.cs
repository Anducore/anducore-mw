using MediaWorks.Core.AI;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using SkiaSharp;

namespace MediaWorks.Services.Ai.Onnx;

/// <summary>
/// Detector de rostos YuNet (OpenCV Zoo — face_detection_yunet_*.onnx).
/// Decodifica as saídas por stride (cls/obj/bbox/kps × 8/16/32) com priors
/// de grid e NMS — equivalente ao postProcess do cv2.FaceDetectorYN.
/// </summary>
public sealed class YuNetFaceDetector : IDisposable
{
    private static readonly int[] Strides = [8, 16, 32];

    private readonly InferenceSession _session;
    private readonly string _inputName;
    private readonly int _inputW, _inputH;

    public YuNetFaceDetector(string modelPath)
    {
        _session = new InferenceSession(modelPath);
        var meta = _session.InputMetadata.First();
        _inputName = meta.Key;
        var d = meta.Value.Dimensions;
        // exports do opencv_zoo têm entrada fixa (ex.: 640×640); cai para 320 se dinâmico
        _inputW = d.Length >= 4 && d[3] > 0 ? d[3] : 320;
        _inputH = d.Length >= 4 && d[2] > 0 ? d[2] : _inputW;
    }

    /// <summary>Detecta rostos; retorna caixas normalizadas 0–1 na imagem original.</summary>
    public IReadOnlyList<FaceBox> Detect(
        byte[] imageBytes, float scoreThreshold = 0.6f, float nmsThreshold = 0.3f)
    {
        using var bmp = SKBitmap.Decode(imageBytes);
        if (bmp is null) return [];
        using var resized = bmp.Resize(
            new SKImageInfo(_inputW, _inputH), SKSamplingOptions.Default);
        if (resized is null) return [];

        // YuNet: blob BGR cru (scale=1, sem subtração de média)
        var s = _inputW;
        var data = new float[3 * s * _inputH];
        for (var y = 0; y < _inputH; y++)
            for (var x = 0; x < s; x++)
            {
                var p = resized.GetPixel(x, y);
                var i = y * s + x;
                data[i] = p.Blue;
                data[s * _inputH + i] = p.Green;
                data[2 * s * _inputH + i] = p.Red;
            }

        var tensor = new DenseTensor<float>(data, [1, 3, _inputH, s]);
        using var results = _session.Run(
            [NamedOnnxValue.CreateFromTensor(_inputName, tensor)]);
        var outs = results.ToDictionary(r => r.Name, r => r.AsTensor<float>());

        var dets = new List<FaceBox>();
        foreach (var stride in Strides)
        {
            if (!outs.TryGetValue($"cls_{stride}", out var cls) ||
                !outs.TryGetValue($"obj_{stride}", out var obj) ||
                !outs.TryGetValue($"bbox_{stride}", out var bbx) ||
                !outs.TryGetValue($"kps_{stride}", out var kps))
                continue;
            var clsA = cls.ToArray(); var objA = obj.ToArray();
            var bbxA = bbx.ToArray(); var kpsA = kps.ToArray();
            var cells = (s / stride) * (_inputH / stride);
            var n = Math.Min(clsA.Length, cells);
            for (var i = 0; i < n; i++)
            {
                var score = (float)Math.Sqrt(Math.Max(0f, clsA[i] * objA[i]));
                if (score < scoreThreshold) continue;

                var w = i % (s / stride);
                var h = i / (s / stride);
                var px = w * stride; var py = h * stride;
                var x1 = px - bbxA[i * 4] * stride;
                var y1 = py - bbxA[i * 4 + 1] * stride;
                var x2 = px + bbxA[i * 4 + 2] * stride;
                var y2 = py + bbxA[i * 4 + 3] * stride;
                if (x2 <= x1 || y2 <= y1) continue;

                var lm = new float[10];
                for (var k = 0; k < 5; k++)
                {
                    lm[k * 2] = (px + kpsA[i * 10 + k * 2] * stride) / s;
                    lm[k * 2 + 1] = (py + kpsA[i * 10 + k * 2 + 1] * stride) / s;
                }
                dets.Add(new FaceBox(
                    Math.Clamp(x1 / s, 0, 1), Math.Clamp(y1 / s, 0, 1),
                    Math.Clamp((x2 - x1) / s, 0, 1), Math.Clamp((y2 - y1) / s, 0, 1),
                    score, lm));
            }
        }
        return Nms(dets, nmsThreshold);
    }

    /// <summary>Non-maximum suppression por IoU.</summary>
    private static List<FaceBox> Nms(List<FaceBox> dets, float iouThreshold)
    {
        var ordered = dets.OrderByDescending(d => d.Score).ToList();
        var keep = new List<FaceBox>();
        while (ordered.Count > 0 && keep.Count < 100)
        {
            var best = ordered[0];
            ordered.RemoveAt(0);
            keep.Add(best);
            ordered.RemoveAll(d => Iou(best, d) > iouThreshold);
        }
        return keep;
    }

    private static float Iou(FaceBox a, FaceBox b)
    {
        var x1 = Math.Max(a.X, b.X); var y1 = Math.Max(a.Y, b.Y);
        var x2 = Math.Min(a.X + a.W, b.X + b.W); var y2 = Math.Min(a.Y + a.H, b.Y + b.H);
        var inter = Math.Max(0, x2 - x1) * Math.Max(0, y2 - y1);
        var union = a.W * a.H + b.W * b.H - inter;
        return union <= 0 ? 0 : inter / union;
    }

    public void Dispose() => _session.Dispose();
}
