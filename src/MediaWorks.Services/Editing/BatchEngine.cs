using MediaWorks.Core.Entities;
using MediaWorks.Core.Tasks;
using MediaWorks.Data;
using MediaWorks.Core.Storage;
using Microsoft.EntityFrameworkCore;

namespace MediaWorks.Services.Editing;

/// <summary>Um passo de um batch set: operação + até 2 argumentos.</summary>
public sealed record BatchStep(string Op, string? A = null, string? B = null);

/// <summary>Set nomeado de passos de batch (persistido em settings como JSON).</summary>
public sealed class BatchSet
{
    public string Name { get; set; } = "";
    public List<BatchStep> Steps { get; set; } = [];
}

/// <summary>
/// Motor de batch estilo ThumbsPlus: aplica uma sequência de passos
/// (rotate/filter/watermark/resize/convert/rename/rating/flag/label/keyword/set)
/// sobre uma lista de arquivos. Passo "set" chama outro set (recursão ≤8).
/// </summary>
public sealed class BatchEngine
{
    private const int MaxDepth = 8;
    private readonly ImageEditService _edits = new();
    private FileOpsService? _ops;
    private readonly CatalogService _catalog;

    /// <summary>Resolve um set pelo nome (passo "set").</summary>
    public delegate List<BatchStep>? SetResolver(string name);

    public BatchEngine(CatalogService catalog) => _catalog = catalog;

    /// <summary>Roda os passos sobre os arquivos; retorna quantos arquivos foram ok.</summary>
    public async Task<int> RunAsync(
        CatalogContext ctx, IStorageProvider storage,
        IReadOnlyList<FileItem> files, IReadOnlyList<BatchStep> steps,
        SetResolver resolveSet, TaskItem? task = null, CancellationToken ct = default)
    {
        var ok = 0;
        var index = 0;
        foreach (var f in files)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                await RunFileAsync(ctx, storage, f, steps, resolveSet, index, 0, ct);
                ok++;
            }
            catch (OperationCanceledException) { throw; }
            catch { /* arquivo falhou — segue com o próximo */ }
            index++;
            if (task is not null)
            { task.DoneItems++; task.Detail = $"{ok}/{files.Count} — {f.Name}"; }
        }
        return ok;
    }

    private async Task RunFileAsync(
        CatalogContext ctx, IStorageProvider storage, FileItem file,
        IReadOnlyList<BatchStep> steps, SetResolver resolveSet,
        int index, int depth, CancellationToken ct)
    {
        var current = file;
        foreach (var step in steps)
        {
            ct.ThrowIfCancellationRequested();
            var next = await ApplyAsync(ctx, storage, current, step,
                resolveSet, index, depth, ct);
            if (next is not null) current = next; // convert/resize trocam o item
        }
    }

    private async Task<FileItem?> ApplyAsync(
        CatalogContext ctx, IStorageProvider storage, FileItem file,
        BatchStep step, SetResolver resolveSet, int index, int depth,
        CancellationToken ct)
    {
        switch (step.Op)
        {
            case "rotate":
                await _edits.RotateAsync(ctx, storage, file, int.Parse(step.A ?? "0"), ct);
                return null;
            case "filter":
                await _edits.ApplyFilterAsync(ctx, storage, file, step.A ?? "", ct);
                return null;
            case "watermark":
                await _edits.WatermarkAsync(ctx, storage, file, step.A ?? "",
                    float.Parse(step.B ?? "0.6", System.Globalization.CultureInfo.InvariantCulture), ct);
                return null;
            case "crop":
                await _edits.CropAsync(ctx, storage, file,
                    int.Parse(step.A?.Split(',')[0] ?? "0"), int.Parse(step.A?.Split(',')[1] ?? "0"),
                    int.Parse(step.B?.Split(',')[0] ?? "0"), int.Parse(step.B?.Split(',')[1] ?? "0"), ct);
                return null;
            case "convert":
                return await _edits.ConvertAsync(ctx, storage, file, step.A ?? "jpg",
                    int.Parse(step.B ?? "90"), ct);
            case "resize":
                return await _edits.ResizeCopyAsync(ctx, storage, file,
                    string.IsNullOrEmpty(step.A) ? null : int.Parse(step.A),
                    string.IsNullOrEmpty(step.B) ? null : int.Parse(step.B), ct);
            case "rename":
                _ops ??= _catalog.CreateFileOps();
                await _ops.RenameAsync(storage, file.Id,
                    BatchRenameService.Apply(step.A ?? "*", file.Name, index), ct);
                return null;
            case "rating":
                await _catalog.SetRatingAsync([file.Id], byte.Parse(step.A ?? "0"), ct);
                return null;
            case "flag":
                await _catalog.SetFlagAsync([file.Id],
                    (sbyte)(step.A == "pick" ? 1 : step.A == "reject" ? -1 : 0), ct);
                return null;
            case "label":
                await _catalog.SetColorLabelAsync([file.Id],
                    step.A is "none" or null ? null : step.A, ct);
                return null;
            case "keyword" when step.A is { } kw:
                if (kw.StartsWith('-'))
                    await RemoveKeywordAsync(ctx, file.Id, kw[1..], ct);
                else
                    await _catalog.AddKeywordsAsync([file.Id], [kw.TrimStart('+')], ct);
                return null;
            case "set" when step.A is { } name && depth < MaxDepth:
                var inner = resolveSet(name);
                if (inner is not null)
                    await RunFileAsync(ctx, storage, file, inner,
                        resolveSet, index, depth + 1, ct);
                return null;
            default:
                return null;
        }
    }

    private static async Task RemoveKeywordAsync(
        CatalogContext ctx, long fileId, string name, CancellationToken ct)
    {
        var links = await ctx.FileKeywords
            .Where(fk => fk.FileItemId == fileId && fk.Keyword.Name == name)
            .ToListAsync(ct);
        ctx.FileKeywords.RemoveRange(links);
        await ctx.SaveChangesAsync(ct);
    }
}
