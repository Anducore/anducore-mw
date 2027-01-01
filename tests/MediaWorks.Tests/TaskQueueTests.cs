using MediaWorks.Core.Entities;
using MediaWorks.Services.Tasks;
using TaskStatus = MediaWorks.Core.Entities.TaskStatus;

namespace MediaWorks.Tests;

public class TaskQueueTests
{
    [Fact]
    public async Task TarefaEnfileiradaExecutaECompleta()
    {
        using var q = new TaskQueue(workers: 1);
        var ran = new TaskCompletionSource<bool>();
        var t = q.Enqueue("teste", TaskKind.Scan, 3, async (task, ct) =>
        {
            for (var i = 1; i <= 3; i++) { task.DoneItems = i; await Task.Delay(1); }
            ran.SetResult(true);
        });

        await Task.WhenAny(ran.Task, Task.Delay(5000));
        Assert.True(ran.Task.IsCompleted);
        // status vira Completed no worker logo após o delegate — esperar transição
        for (var i = 0; i < 500 && t.Status != TaskStatus.Completed; i++)
            await Task.Delay(10);
        Assert.Equal(TaskStatus.Completed, t.Status);
        Assert.Equal(1.0, t.Progress, 3);
    }

    [Fact]
    public async Task CancelamentoInterrompeTarefa()
    {
        using var q = new TaskQueue(workers: 1);
        var t = q.Enqueue("longa", TaskKind.Scan, 0, async (_, ct) =>
        {
            await Task.Delay(60000, ct);
        });
        await Task.Delay(100);
        q.Cancel(t);
        await Task.Delay(300);
        Assert.Equal(TaskStatus.Cancelled, t.Status);
    }

    [Fact]
    public async Task ExcecaoMarcaTarefaComoFalha()
    {
        using var q = new TaskQueue(workers: 1);
        var t = q.Enqueue("falha", TaskKind.Scan, 0, (_, _) =>
            throw new InvalidOperationException("boom"));
        await Task.Delay(500);
        Assert.Equal(TaskStatus.Failed, t.Status);
        Assert.Equal("boom", t.Error);
    }
}
