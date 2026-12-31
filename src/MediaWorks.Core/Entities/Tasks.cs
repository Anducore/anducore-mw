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

/// <summary>Sessão de uma instância do MediaWorks conectada ao catálogo (multi-instância).</summary>
public class CatalogSession
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string MachineName { get; set; } = string.Empty;
    public string UserName { get; set; } = string.Empty;
    public string? AppVersion { get; set; }
    public DateTime StartedUtc { get; set; } = DateTime.UtcNow;
    /// <summary>Último sinal de vida; sessões sem heartbeat recente são consideradas mortas.</summary>
    public DateTime HeartbeatUtc { get; set; } = DateTime.UtcNow;
}
