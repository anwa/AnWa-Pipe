using System.Windows.Threading;

namespace AnWaPipe.Windows;

/// <summary>Reports on the thread of the window when another program has written the open plan.</summary>
internal sealed class FileWatch : IDisposable
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly Action _changed;
    private FileSystemWatcher? _watcher;

    public FileWatch(Action changed)
    {
        _changed = changed;
        _timer.Tick += OnTick;
    }

    public string? File { get; private set; }

    public void Watch(string? file)
    {
        if (string.Equals(file, File, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        Dispose();
        File = file;
        if (file is null || Path.GetDirectoryName(Path.GetFullPath(file)) is not { } folder)
        {
            return;
        }

        try
        {
            // The plan is written to a temporary file that then takes its name.
            _watcher = new FileSystemWatcher(folder, Path.GetFileName(file));
            _watcher.Changed += OnEvent;
            _watcher.Created += OnEvent;
            _watcher.Renamed += OnEvent;
            _watcher.EnableRaisingEvents = true;
        }
        catch (Exception exception) when (exception is IOException or ArgumentException or UnauthorizedAccessException)
        {
            // Some network drives cannot be watched; the plan then only changes when it is opened again.
            _watcher?.Dispose();
            _watcher = null;
        }
    }

    public void Dispose()
    {
        _timer.Stop();
        _watcher?.Dispose();
        _watcher = null;
    }

    private void OnEvent(object sender, FileSystemEventArgs e) => _timer.Dispatcher.BeginInvoke(() =>
    {
        // One save causes several events.
        if (ReferenceEquals(sender, _watcher))
        {
            _timer.Stop();
            _timer.Start();
        }
    });

    private void OnTick(object? sender, EventArgs e)
    {
        // An open dialog works with the plan as it is.
        if (!System.Windows.Interop.ComponentDispatcher.IsThreadModal)
        {
            _timer.Stop();
            _changed();
        }
    }
}
