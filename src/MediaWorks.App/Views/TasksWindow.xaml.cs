using System.Windows;
using System.Windows.Threading;
using MediaWorks.Core.Tasks;

namespace MediaWorks.App.Views;

/// <summary>Janela de tarefas em background: lista, progresso e ETA.</summary>
public partial class TasksWindow
{
    private readonly ITaskQueue _queue;
    private readonly DispatcherTimer _timer;

    public TasksWindow(ITaskQueue queue)
    {
        _queue = queue;
        InitializeComponent();
        Refresh();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _timer.Tick += (_, _) => Refresh();
        _timer.Start();
    }

    private void Refresh()
    {
        var tasks = _queue.Tasks;
        TaskList.ItemsSource = null;
        TaskList.ItemsSource = tasks;
    }

    private void OnCancelSelected(object sender, RoutedEventArgs e)
    {
        if (TaskList.SelectedItem is TaskItem t)
            _queue.Cancel(t);
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosed(EventArgs e)
    {
        _timer.Stop();
        base.OnClosed(e);
    }
}
