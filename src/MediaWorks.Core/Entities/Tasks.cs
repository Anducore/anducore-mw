namespace MediaWorks.Core.Entities;

public enum TaskKind
{
    Thumbnails = 0,
    Scan,
    Batch,
    Import,
    Export,
    CloudSync,
    Other
}

public enum TaskStatus
{
    Queued = 0,
    Running,
    Paused,
    Completed,
    Failed,
    Cancelled
}

/// <summary>Registro persistido de uma tarefa em background.</summary>
public class TaskRecord
{
    public long Id { get; set; }
    public TaskKind Kind { get; set; }
    public string Name { get; set; } = string.Empty;
    public TaskStatus Status { get; set; }
    public int TotalItems { get; set; }
    public int DoneItems { get; set; }
    public string? Detail { get; set; }
    /// <summary>Lock de execução para multi-instância: instância que detém a tarefa.</summary>
    public string? OwnerInstance { get; set; }
    public DateTime QueuedUtc { get; set; } = DateTime.UtcNow;
    public DateTime? StartedUtc { get; set; }
    public DateTime? FinishedUtc { get; set; }
    public string? Error { get; set; }
}
