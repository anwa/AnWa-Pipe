using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

using AnWaPipe.Core.Planning;
using AnWaPipe.Core.Rooms;

using AnWaSoft.Design.Wpf.Controls;
using AnWaSoft.Design.Wpf.Status;

using MaterialDesignThemes.Wpf;

using Microsoft.Win32;

namespace AnWaPipe.Windows;

/// <summary>The planning of a technical room: lists, 3D view, drawing and properties of one plan.</summary>
public partial class PlanView : UserControl
{
    private PlanSession? _session;
    private bool _updating;
    private bool _keepView;
    private bool _dark;
    private readonly FileWatch _watch;

    public PlanView()
    {
        InitializeComponent();
        _watch = new FileWatch(OnFileChanged);
    }

    public PartScene View => Scene;

    public void Show(PlanSession session)
    {
        _session = session;
        session.Changed += Refresh;
        session.Opened += OnOpened;
        session.Refused += OnRefused;
        Scene.Picked += (tag, point) => session.Pick(tag, new(point.X, point.Y, point.Z));
        Properties.Start(session);
        Water.Start(session);
        Refresh();
    }

    /// <summary>The session outlives the window; this view no longer follows it.</summary>
    public void Stop()
    {
        if (_session is not null)
        {
            _session.Changed -= Refresh;
            _session.Opened -= OnOpened;
            _session.Refused -= OnRefused;
            _watch.Dispose();
            Properties.Stop();
            Water.Stop();
        }
    }

    public void ApplyTheme(bool dark)
    {
        _dark = dark;
        Scene.ApplyTheme(dark);
        Drawing.InvalidateVisual();
        Water.InvalidateChart();
        if (_session is not null)
        {
            Refresh();
        }
    }

    /// <summary>Asks before unsaved changes are lost; true when the plan may be replaced or closed.</summary>
    public bool ConfirmDiscard()
    {
        Properties.Commit();
        return !_session!.History.IsChanged
            || MessageDialog.Confirm(
                Window.GetWindow(this),
                L.F($"The plan \"{_session.Plan.Name}\" has changes that are not saved."),
                L.T("Discard changes?"),
                L.T("Discard"),
                L.T("Cancel"),
                StatusKind.Warning);
    }

    private void Refresh()
    {
        PlanSession session = _session!;
        RoomPlan plan = session.Plan;
        PlanTitle.Text = session.History.IsChanged ? $"{plan.Name} *" : plan.Name;
        PlanTitle.ToolTip = session.History.File;
        UndoButton.IsEnabled = session.History.CanUndo;
        RedoButton.IsEnabled = session.History.CanRedo;
        RoomOnly.Visibility = plan.Pool is null ? Visibility.Collapsed : Visibility.Visible;
        if (plan.Pool is null)
        {
            RoomOnly.IsChecked = false;
        }

        _watch.Watch(session.History.File);
        IReadOnlyList<PlanProblem> problems = [.. session.Model.Problems, .. session.Check.Problems];
        _updating = true;
        Fill(Devices, [.. plan.Devices.Select(d => new Row(d.Name, new PlanSelection(Device: d.Id)))], s => s.Device == session.Selection.Device && s.Device is not null);
        Fill(Routes, [.. plan.Routes.Select(r => new Row(r.Name, new PlanSelection(Route: r.Id, Section: 0)))], s => s.Route == session.Selection.Route && s.Route is not null);
        Problems.ItemsSource = problems.OrderByDescending(p => p.IsError).Select(p => new ProblemRow(
            p.Message,
            new PlanSelection(p.Device, p.Route, p.Route is null ? null : p.Section ?? 0),
            p.IsError ? PackIconKind.AlertCircle : PackIconKind.AlertOutline,
            (Brush)FindResource(p.IsError ? "AnWaSoft.Brush.Status.Error" : "AnWaSoft.Brush.Status.Warning"))).ToList();
        ProblemTitle.Text = problems.Count == 0 ? L.T("No problems found") : L.T("Problems");
        _updating = false;

        HintText.Text = session.ConnectFrom is null
            ? L.T("Click a green connection to lay a pipe. Drag devices, pipes and valves in the drawing. Turn the 3D view with the right mouse button.")
            : L.T("Now click the second connection, or a pipe for a branch.");
        CancelConnection.Visibility = session.ConnectFrom is null ? Visibility.Collapsed : Visibility.Visible;

        Parts.ItemsSource = PartsList.Create(session.Model.Pipes.Select(p => p.Pipe), session.Model.Fittings.Select(f => f.Fitting));
        Unconfirmed.Visibility = session.Model.Pipes.Any(p => !p.IsConfirmed) ? Visibility.Visible : Visibility.Collapsed;
        Drawing.Show(session);
        try
        {
            Scene.Show(SceneBuilder.Create(session), _keepView);
            _keepView = true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Scene.Show(new SceneContent([], default, 0));
            OnRefused(exception.Message);
        }
    }

    private static void Fill(ListBox list, IReadOnlyList<Row> rows, Func<PlanSelection, bool> isSelected)
    {
        // The rows are kept when nothing changed, so that the keyboard focus stays in the list.
        if (list.ItemsSource is not IReadOnlyList<Row> old || !old.SequenceEqual(rows))
        {
            list.ItemsSource = rows;
        }

        list.SelectedItem = rows.FirstOrDefault(r => isSelected(r.Selection));
    }

    private void OnRowSelected(object sender, SelectionChangedEventArgs e)
    {
        if (!_updating && ((ListBox)sender).SelectedItem is IRow row)
        {
            _session!.Select(row.Selection);
        }
    }

    private void OnSelectRoom(object sender, RoutedEventArgs e) => _session!.Select(new PlanSelection());

    private void OnAddDevice(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = AddDevice };
        IReadOnlyList<Device> devices = PlanTemplates.Devices();
        if (_session!.Plan.Pool is not null)
        {
            // The passage of the room alone has one side only; beside a pool there is one with two.
            string passage = PlanTemplates.PoolDevices()[^1].Name;
            devices = [.. PlanTemplates.PoolDevices(), .. devices.Where(d => d.Name != passage)];
        }

        foreach (Device device in devices)
        {
            var item = new MenuItem { Header = device.Name };
            item.Click += (_, _) =>
            {
                RoomPlan plan = PlanEditor.Place(_session!.Plan, device);
                _session.Change(plan, new PlanSelection(Device: plan.Devices[^1].Id));
            };
            menu.Items.Add(item);
        }

        menu.IsOpen = true;
    }

    private void OnRoomOnly(object sender, RoutedEventArgs e) => Drawing.RoomOnly = RoomOnly.IsChecked == true;

    private void OnViewSelected(object sender, SelectionChangedEventArgs e)
    {
        if (Drawing is not null && Views.SelectedIndex >= 0)
        {
            Drawing.Direction = (PlanDirection)Views.SelectedIndex;
        }
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        bool typing = e.OriginalSource is TextBox;
        bool control = Keyboard.Modifiers == ModifierKeys.Control;
        switch (e.Key)
        {
            case Key.Escape when _session!.ConnectFrom is not null:
                _session.CancelConnection();
                break;
            case Key.Delete when !typing:
                Properties.DeleteSelected();
                break;
            case Key.Z when control && !typing:
                _session!.Undo();
                break;
            case Key.Y when control && !typing:
                _session!.Redo();
                break;
            case Key.S when control:
                Save(_session!.History.File);
                break;
            case Key.O when control:
                OnOpen(this, e);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void OnUndo(object sender, RoutedEventArgs e) => _session!.Undo();

    private void OnRedo(object sender, RoutedEventArgs e) => _session!.Redo();

    private void OnAutomatic(object sender, RoutedEventArgs e)
    {
        Properties.Commit();
        var window = new AutoWindow(_session!, _dark) { Owner = Window.GetWindow(this) };
        if (window.ShowDialog() == true)
        {
            _session!.Change(window.Chosen!, new PlanSelection());
        }
    }

    /// <summary>Claude or another program has written the open plan.</summary>
    private void OnFileChanged()
    {
        PlanHistory history = _session!.History;
        RoomPlan plan;
        try
        {
            plan = PlanFile.Load(history.File!);
        }
        catch (Exception exception) when (exception is PlanException or IOException or UnauthorizedAccessException)
        {
            // Removed or damaged from outside: the open plan stays and can be saved again.
            return;
        }

        // The own save also arrives here.
        if (PlanFile.Write(plan) == PlanFile.Write(history.SavedPlan))
        {
            return;
        }

        Properties.Commit();
        if (!history.IsChanged || MessageDialog.Confirm(
            Window.GetWindow(this),
            L.T("Your changes are not saved. If you load the plan, they become an undo step. If you keep them, saving replaces the other changes."),
            L.T("Another program has changed the plan"),
            L.T("Load"),
            L.T("Keep my changes"),
            StatusKind.Warning))
        {
            _session.Reload(plan);
        }
    }

    private void OnCancelConnection(object sender, RoutedEventArgs e) => _session!.CancelConnection();

    private void OnNew(object sender, RoutedEventArgs e)
    {
        if (ConfirmDiscard())
        {
            _session!.Open(PlanTemplates.Empty(), null);
        }
    }

    private void OnExample(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = (Button)sender };
        foreach ((string name, Func<RoomPlan> create) in new (string, Func<RoomPlan>)[]
        {
            (L.T("Example room"), PlanTemplates.Example),
            (L.T("Example with pool"), PlanTemplates.ExampleWithPool)
        })
        {
            var item = new MenuItem { Header = name };
            item.Click += (_, _) =>
            {
                if (ConfirmDiscard())
                {
                    _session!.Open(create(), null);
                }
            };
            menu.Items.Add(item);
        }

        menu.IsOpen = true;
    }

    private void OnOpen(object sender, RoutedEventArgs e)
    {
        if (!ConfirmDiscard())
        {
            return;
        }

        var dialog = new OpenFileDialog { Filter = Filter };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true)
        {
            return;
        }

        try
        {
            _session!.Open(PlanFile.Load(dialog.FileName), dialog.FileName);
        }
        catch (Exception exception) when (exception is PlanException or IOException or UnauthorizedAccessException)
        {
            MessageDialog.Show(Window.GetWindow(this), exception.Message, L.T("The plan could not be opened"), StatusKind.Error, L.T("OK"));
        }
    }

    private void OnSave(object sender, RoutedEventArgs e) => Save(_session!.History.File);

    private void OnSaveAs(object sender, RoutedEventArgs e) => Save(null);

    private void Save(string? file)
    {
        Properties.Commit();
        if (file is null)
        {
            string name = string.Concat(_session!.Plan.Name.Split(Path.GetInvalidFileNameChars()));
            var dialog = new SaveFileDialog { Filter = Filter, DefaultExt = PlanFile.Extension, FileName = name };
            if (dialog.ShowDialog(Window.GetWindow(this)) != true)
            {
                return;
            }

            file = dialog.FileName;
        }

        try
        {
            PlanFile.Save(_session!.Plan, file);
            _session.Saved(file);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            MessageDialog.Show(Window.GetWindow(this), exception.Message, L.T("The plan could not be saved"), StatusKind.Error, L.T("OK"));
        }
    }

    private static string Filter => $"{L.T("AnWa-Pipe plan")} (*{PlanFile.Extension})|*{PlanFile.Extension}";

    private void OnOpened() => _keepView = false;

    private void OnRefused(string message) => MessageDialog.Show(Window.GetWindow(this), message, L.T("This is not possible"), StatusKind.Warning, L.T("OK"));

    private interface IRow
    {
        PlanSelection Selection { get; }
    }

    private sealed record Row(string Text, PlanSelection Selection) : IRow;

    private sealed record ProblemRow(string Text, PlanSelection Selection, PackIconKind Icon, Brush Brush) : IRow;
}
