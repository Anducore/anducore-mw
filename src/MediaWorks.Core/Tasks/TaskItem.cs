using MediaWorks.Core.Entities;
using TaskStatus = MediaWorks.Core.Entities.TaskStatus;

namespace MediaWorks.Core.Tasks;

/// <summary>Estado em tempo de execução de uma tarefa em background.</summary>
public class TaskItem
{
    public long Id { get; set; }
    public required string Name { get; set; }
    public TaskKind Kind { get; set; }
    public TaskStatus Status { get; set; } = TaskStatus.Queued;
    public int TotalItems { get; set; }
    public int DoneItems { get; set; }
    public string? Detail { get; set; }
    public string? Error { get; set; }
    public DateTime QueuedUtc { get; set; } = DateTime.UtcNow;
    public DateTime? StartedUtc { get; set; }
    public DateTime? FinishedUtc { get; set; }

    public double Progress => TotalItems > 0 ? (double)DoneItems / TotalItems : 0;

    /// <summary>ETA estimado pela taxa média desde o início; null se indeterminado.</summary>
    public TimeSpan? Eta
    {
        get
        {
            if (Status != TaskStatus.Running || StartedUtc is null || DoneItems <= 0 || TotalItems <= 0)
                return null;
            var elapsed = DateTime.UtcNow - StartedUtc.Value;
            var rate = DoneItems / elapsed.TotalSeconds;
            if (rate <= 0) return null;
            return TimeSpan.FromSeconds((TotalItems - DoneItems) / rate);
        }
    }
}

/// <summary>Unidade de trabalho a executar pela fila.</summary>
public sealed class WorkItem
{
    public required TaskItem Task { get; init; }
    public required Func<TaskItem, CancellationToken, Task> Execute { get; init; }
}

/// <summary>Fila de tarefas em background do MediaWorks.</summary>
public interface ITaskQueue
{
    IReadOnlyList<TaskItem> Tasks { get; }
    event EventHandler? Changed;
    TaskItem Enqueue(string name, TaskKind kind, int totalItems,
        Func<TaskItem, CancellationToken, Task> execute, string? detail = null);
    void Cancel(TaskItem task);
}
