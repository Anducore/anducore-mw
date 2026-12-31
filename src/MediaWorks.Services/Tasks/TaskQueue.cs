using System.Collections.Concurrent;
using System.Threading.Channels;
using MediaWorks.Core.Entities;
using MediaWorks.Core.Tasks;
using TaskStatus = MediaWorks.Core.Entities.TaskStatus;

namespace MediaWorks.Services.Tasks;

/// <summary>
/// Fila de tarefas em background (Channel + workers). Notifica a UI via <see cref="Changed"/>.
/// </summary>
public class TaskQueue : ITaskQueue, IDisposable
{
    private readonly Channel<WorkItem> _channel = Channel.CreateUnbounded<WorkItem>();
    private readonly ConcurrentDictionary<long, TaskItem> _tasks = new();
    private readonly ConcurrentDictionary<long, CancellationTokenSource> _cancels = new();
    private readonly List<global::System.Threading.Tasks.Task> _workers = new();
    private long _nextId;

    public TaskQueue(int workers = 2)
    {
        for (var i = 0; i < workers; i++)
            _workers.Add(global::System.Threading.Tasks.Task.Run(WorkerLoop));
    }

    public IReadOnlyList<TaskItem> Tasks =>
        _tasks.Values.OrderByDescending(t => t.QueuedUtc).ToList();

    public event EventHandler? Changed;

    public TaskItem Enqueue(string name, TaskKind kind, int totalItems,
        Func<TaskItem, CancellationToken, Task> execute, string? detail = null)
    {
        var task = new TaskItem
        {
            Id = Interlocked.Increment(ref _nextId),
            Name = name,
            Kind = kind,
            TotalItems = totalItems,
            Detail = detail
        };
        _tasks[task.Id] = task;
        _cancels[task.Id] = new CancellationTokenSource();
        _channel.Writer.TryWrite(new WorkItem { Task = task, Execute = execute });
        Changed?.Invoke(this, EventArgs.Empty);
        return task;
    }

    public void Cancel(TaskItem task)
    {
        if (_cancels.TryGetValue(task.Id, out var cts))
            cts.Cancel();
        if (task.Status is TaskStatus.Queued)
        {
            task.Status = TaskStatus.Cancelled;
            task.FinishedUtc = DateTime.UtcNow;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public void ReportProgress(TaskItem task, int doneItems, string? detail = null)
    {
        task.DoneItems = doneItems;
        if (detail is not null) task.Detail = detail;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private async Task WorkerLoop()
    {
        await foreach (var item in _channel.Reader.ReadAllAsync())
        {
            var t = item.Task;
            if (t.Status == TaskStatus.Cancelled) continue;
            t.Status = TaskStatus.Running;
            t.StartedUtc = DateTime.UtcNow;
            Changed?.Invoke(this, EventArgs.Empty);
            try
            {
                await item.Execute(t, _cancels[t.Id].Token);
                if (t.Status == TaskStatus.Running)
                    t.Status = TaskStatus.Completed;
            }
            catch (OperationCanceledException)
            {
                t.Status = TaskStatus.Cancelled;
            }
            catch (Exception ex)
            {
                t.Status = TaskStatus.Failed;
                t.Error = ex.Message;
            }
            finally
            {
                t.FinishedUtc = DateTime.UtcNow;
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public void Dispose()
    {
        _channel.Writer.Complete();
        foreach (var c in _cancels.Values) c.Cancel();
    }
}
