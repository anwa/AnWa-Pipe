using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Planning;
using AnWaPipe.Core.Purchasing;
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
    private SceneDrag? _drag;
    private readonly FileWatch _watch;

    /// <summary>The rows of the parts list that show their single pieces, and the chosen ones.</summary>
    private readonly HashSet<string> _expanded = [];
    private HashSet<string> _chosen = [];
    private const string Consumable = "consumable|";
    private const string Extra = "extra|";

    public PlanView()
    {
        InitializeComponent();
        _watch = new FileWatch(OnFileChanged);
        Properties.DeletePieces = DeletePieces;

        // The other pages show the plan without a pipe run that is not accepted yet.
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible)
            {
                _session?.CancelProposal();
            }
        };
    }

    public PartScene View => Scene;

    public void Show(PlanSession session)
    {
        _session = session;
        session.Changed += Refresh;
        session.Opened += OnOpened;
        session.Refused += OnRefused;
        session.Moved += ShowViews;
        Scene.Picked += (tag, point) =>
        {
            if (Keyboard.Modifiers == ModifierKeys.Control && tag is PlanPiece piece && session.ConnectFrom is null && session.Proposal is null)
            {
                session.Toggle(piece);
            }
            else
            {
                session.Pick(tag, new(point.X, point.Y, point.Z));
            }
        };
        Scene.Missed += session.PickNothing;
        Scene.Grabbed = (tag, point, mouse, camera) =>
        {
            Vec3 place = new(point.X, point.Y, point.Z);
            _drag = Keyboard.Modifiers != ModifierKeys.Control && session.Grip(tag, place) is { } grip ? new SceneDrag(session, grip, camera, place, mouse) : null;
            return _drag is not null;
        };
        Scene.Dragged = mouse =>
        {
            _drag?.Move(mouse, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
            return !session.IsHeld;
        };
        Scene.Dropped += accept => _drag?.End(accept);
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
            _session.Moved -= ShowViews;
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

        HintText.Text = session.Proposal is { } proposal
            ? L.F($"Preview of the new pipe run, course {proposal.Index + 1} of {proposal.Plans.Count}. All courses and the alignment of the devices are on the right.")
            : session.Link is not null ? L.T("Two connections are chosen, marked with 1 and 2. On the right you align them or join them. Esc cancels.")
            : session.ConnectFrom is null
            ? L.T("Click a green connection to attach a part or to join it with a second one. Drag devices, pipes and fittings in every view; in 3D, Shift moves a device up and down.")
            : session.ConnectFrom is PipeTarget ? L.T("Now click the second connection, or a pipe for a branch.")
            : L.T("Choose the next part on the right. Or click a second connection or a pipe: in one line, a straight pipe joins them.");
        CancelConnection.Visibility = session.ConnectFrom is null && session.Proposal is null ? Visibility.Collapsed : Visibility.Visible;
        AcceptConnection.Visibility = session.Proposal is null ? Visibility.Collapsed : Visibility.Visible;
        NextCourse.Visibility = session.Proposal is { Plans.Count: > 1 } ? Visibility.Visible : Visibility.Collapsed;

        FillParts();
        Unconfirmed.Visibility = session.Model.Pipes.Any(p => !p.IsConfirmed) ? Visibility.Visible : Visibility.Collapsed;
        ShowViews();
        Dispatcher.BeginInvoke(KeepFocus, System.Windows.Threading.DispatcherPriority.ContextIdle);
    }

    /// <summary>When the button that was clicked is gone, the keys still have to reach the plan.</summary>
    private void KeepFocus()
    {
        if (IsVisible && !IsKeyboardFocusWithin && Window.GetWindow(this) is { IsActive: true } window && (Keyboard.FocusedElement is null || Keyboard.FocusedElement == window))
        {
            Drawing.Focus();
        }
    }

    /// <summary>The drawing and the 3D view, also while the mouse moves something.</summary>
    private void ShowViews()
    {
        PlanSession session = _session!;
        Drawing.Show(session);
        try
        {
            Scene.Show(SceneBuilder.Create(session, XRay.IsChecked == true), _keepView);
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

    private void FillParts()
    {
        PlanSession session = _session!;
        List<PartRow> rows = [];
        foreach (PieceGroup group in PlanPieces.Create(session.Model))
        {
            string key = $"{group.Article}|{group.Description}";
            bool several = group.Pieces.Count > 1;
            bool open = several && _expanded.Contains(key);
            rows.Add(new PartRow(key, L.F($"{group.Pieces.Count} ×"), group.Description, several ? group.Article : $"{group.Article} · {PlaceOf(group.Pieces[0])}", group.Pieces, several, open));
            if (open)
            {
                rows.AddRange(group.Pieces.Select(p => new PartRow($"{key}|{p.IsPipe}{p.Place}", string.Empty, PlaceOf(p), $"X {p.Place.X:0}  Y {p.Place.Y:0}  Z {p.Place.Z:0}", [p], false, false)));
            }
        }

        if ((((App)Application.Current).Settings.Purchase ?? new PurchaseOptions()).Glue)
        {
            rows.AddRange(PurchasePlan.Consumables(session.Plan, session.Model, session.Library)
                .Select(r => new PartRow($"{Consumable}{r.Article.Number}", L.F($"{r.Quantity} ×"), r.Part!.Name, $"{r.Article.Number} · {L.T("Consumable")}", [], false, false)));
        }

        IReadOnlyList<WaitingRow> waiting = PurchasePlan.Wait(session.Plan, session.Library);
        rows.InsertRange(0, waiting.Select((w, i) => new PartRow(
            $"{Extra}{w.Number}|{w.Name}", L.F($"{w.Quantity} ×"), w.Name, w.Number.Length == 0 ? L.T("not installed yet") : $"{w.Number} · {L.T("not installed yet")}",
            [], false, false, i, session.Plan.Extras![i].Device is not null)));

        if (session.Pieces.Count == 0)
        {
            // Consumables and extras have no pieces and keep their mark.
            _chosen.RemoveWhere(key => !key.StartsWith(Consumable, StringComparison.Ordinal) && !key.StartsWith(Extra, StringComparison.Ordinal));
        }

        // What was clicked in a view is also marked here, when its row is visible.
        HashSet<PlanPiece> pieces = [.. session.Pieces];
        if (!pieces.SetEquals(rows.Where(r => _chosen.Contains(r.Key)).SelectMany(r => r.Pieces)))
        {
            HashSet<string> others = [.. rows.Where(r => r.Pieces.Count == 0).Select(r => r.Key)];
            _chosen = [.. _chosen.Where(others.Contains), .. rows.Where(r => r.Pieces is [var piece] && pieces.Contains(piece)).Select(r => r.Key)];
        }

        bool updating = _updating;
        _updating = true;
        if (Parts.ItemsSource is not List<PartRow> old || !old.Select(r => (r.Key, r.IsOpen, r.Quantity, r.Detail)).SequenceEqual(rows.Select(r => (r.Key, r.IsOpen, r.Quantity, r.Detail))))
        {
            Parts.ItemsSource = rows;
        }

        foreach (PartRow row in Parts.Items)
        {
            if (_chosen.Contains(row.Key) != Parts.SelectedItems.Contains(row))
            {
                if (_chosen.Contains(row.Key))
                {
                    Parts.SelectedItems.Add(row);
                }
                else
                {
                    Parts.SelectedItems.Remove(row);
                }
            }
        }

        _updating = updating;

        string PlaceOf(PlanPiece piece) => L.F($"{session.Plan.FindRoute(piece.Route)?.Name}, section {piece.Section + 1}");
    }

    private void OnPartsSelected(object sender, SelectionChangedEventArgs e)
    {
        if (!_updating)
        {
            PartRow[] rows = [.. Parts.SelectedItems.Cast<PartRow>()];
            _chosen = [.. rows.Select(r => r.Key)];
            _session!.SelectPieces([.. rows.SelectMany(r => r.Pieces).Distinct()]);
        }
    }

    private void OnExpand(object sender, RoutedEventArgs e) => Expand((PartRow)((Button)sender).DataContext, null);

    /// <param name="open">Null to change the state.</param>
    private void Expand(PartRow row, bool? open)
    {
        if (row.CanExpand && row.IsOpen != (open ?? !row.IsOpen))
        {
            if (!_expanded.Remove(row.Key))
            {
                _expanded.Add(row.Key);
            }

            FillParts();
        }
    }

    /// <summary>The arrow keys open and close a row, like in a tree.</summary>
    private void OnPartsKey(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Left or Key.Right && Parts.SelectedItem is PartRow { CanExpand: true } row)
        {
            Expand(row, e.Key == Key.Right);
            (Parts.ItemContainerGenerator.ContainerFromItem(Parts.SelectedItem) as ListBoxItem)?.Focus();
            e.Handled = true;
        }
    }

    private void OnMoreExtras(object sender, RoutedEventArgs e) => ChangeExtra((PartRow)((Button)sender).DataContext, 1);

    private void OnFewerExtras(object sender, RoutedEventArgs e) => ChangeExtra((PartRow)((Button)sender).DataContext, -1);

    private void ChangeExtra(PartRow row, int pieces)
    {
        _session!.CancelProposal();
        int quantity = _session.Plan.Extras![row.Extra!.Value].Quantity + pieces;
        _session.Try(() => PlanExtras.SetQuantity(_session.Plan, row.Extra.Value, quantity));
    }

    private void OnPlaceExtra(object sender, RoutedEventArgs e)
    {
        _session!.CancelProposal();
        Place(_session.Plan.Extras![((PartRow)((Button)sender).DataContext).Extra!.Value].Device!);
    }

    /// <summary>Puts a device on the first free place. A piece that waits in the project is used first.</summary>
    private void Place(Device device)
    {
        if (device.Mount is { OnPool: true } && _session!.Plan.Pool is null)
        {
            OnRefused(L.T("This device belongs to a pool. Add a pool to the plan first."));
            return;
        }

        RoomPlan plan = PlanEditor.Place(PlanExtras.TakeDevice(_session!.Plan, device.Name), device);
        _session.Change(plan, new PlanSelection(Device: plan.Devices[^1].Id));
    }

    /// <summary>Removes the chosen parts that are not installed yet.</summary>
    private bool DeleteExtras()
    {
        int[] extras = [.. Parts.SelectedItems.Cast<PartRow>().Where(r => r.Extra is not null).Select(r => r.Extra!.Value).OrderDescending()];
        if (extras.Length > 0)
        {
            _session!.Change(extras.Aggregate(_session.Plan, (plan, i) => PlanExtras.SetQuantity(plan, i, 0)));
        }

        return extras.Length > 0;
    }

    private void DeletePieces()
    {
        IReadOnlyList<PlanPiece> pieces = _session!.Pieces;
        int removable = pieces.Count(p => PlanBuilder.CanRemove(_session.Model, p));
        if (removable == 0)
        {
            OnRefused(L.T("A coupling between two stock pipes follows from their length and cannot be removed."));
        }
        else if (pieces.Count == 1 || MessageDialog.Confirm(
            Window.GetWindow(this),
            L.F($"{removable} parts will be removed. Pipes in one line are joined, all others get an open end."),
            L.T("Remove the chosen parts?"),
            L.T("Remove"),
            L.T("Cancel"),
            StatusKind.Warning))
        {
            _session.Change(PlanBuilder.Remove(_session.Plan, _session.Library, pieces), new PlanSelection());
        }
    }

    private void OnXRay(object sender, RoutedEventArgs e) => Refresh();

    private void OnSelectRoom(object sender, RoutedEventArgs e) => _session!.Select(new PlanSelection());

    private void OnAddDevice(object sender, RoutedEventArgs e)
    {
        _session!.CancelProposal();
        var menu = new ContextMenu { PlacementTarget = AddDevice };
        IReadOnlyList<DeviceEntry> own = ((App)Application.Current).Catalog.Devices;
        int shipped = DeviceLibrary.For(_session.Plan, []).Count;
        IReadOnlyList<Device> devices = DeviceLibrary.For(_session.Plan, own);
        int makers = devices.Count - DeviceLibrary.OfMakers().Count;
        for (int i = 0; i < devices.Count; i++)
        {
            Device device = devices[i];
            if (i > 0 && (i == devices.Count - shipped || i == makers))
            {
                menu.Items.Add(new Separator());
            }

            var item = new MenuItem { Header = device.Name.Replace("_", "__", StringComparison.Ordinal) };
            item.Click += (_, _) => Place(device);
            ItemsControl target = menu;
            if (i >= makers && (device.Function is DeviceFunction.Heating or DeviceFunction.UvLamp))
            {
                // Several sizes of the same kind share an entry.
                string group = device.Function == DeviceFunction.Heating ? L.T("Heat pumps") : L.T("UV lamps of makers");
                target = menu.Items.OfType<MenuItem>().FirstOrDefault(m => Equals(m.Header, group)) ?? new MenuItem { Header = group };
                if (!menu.Items.Contains(target))
                {
                    menu.Items.Add(target);
                }
            }

            target.Items.Add(item);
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
            case Key.Escape when _session!.Moving is not null:
                Drawing.CancelDrag();
                Scene.CancelDrag();
                break;
            case Key.Escape when _session!.Proposal is not null:
            case Key.Delete when !typing && _session!.Proposal is not null:
                _session.CancelProposal();
                break;
            case Key.Enter when _session!.Proposal is not null && e.OriginalSource is not (TextBox or Button):
                _session.AcceptProposal();
                break;
            case Key.Escape when _session!.ConnectFrom is not null:
                _session.CancelConnection();
                break;
            case Key.Delete when !typing && Parts.IsKeyboardFocusWithin && DeleteExtras():
                break;
            case Key.Delete when !typing && _session!.Pieces.Count > 0:
                DeletePieces();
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
        _session!.CancelProposal();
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

    private void OnCancelConnection(object sender, RoutedEventArgs e)
    {
        _session!.CancelProposal();
        _session.CancelConnection();
    }

    private void OnAcceptConnection(object sender, RoutedEventArgs e) => _session!.AcceptProposal();

    private void OnNextCourse(object sender, RoutedEventArgs e)
    {
        if (_session!.Proposal is { } proposal)
        {
            _session.ShowProposal((proposal.Index + 1) % proposal.Plans.Count);
        }
    }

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
            PlanFile.Save(_session!.History.Current, file);
            _session.Saved(file);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            MessageDialog.Show(Window.GetWindow(this), exception.Message, L.T("The plan could not be saved"), StatusKind.Error, L.T("OK"));
        }
    }

    private static string Filter => $"{L.T("AnWa-Pipe plan")} (*{PlanFile.Extension})|*{PlanFile.Extension}";

    private void OnFitDrawing(object sender, RoutedEventArgs e) => Drawing.FitView();

    private void OnOpened()
    {
        _keepView = false;
        Drawing.FitView();
    }

    private void OnRefused(string message) => MessageDialog.Show(Window.GetWindow(this), message, L.T("This is not possible"), StatusKind.Warning, L.T("OK"));

    private interface IRow
    {
        PlanSelection Selection { get; }
    }

    private sealed record Row(string Text, PlanSelection Selection) : IRow;

    /// <summary>A row of the parts list: equal pieces, a single piece below them, a consumable, or something that is not installed yet.</summary>
    /// <param name="Extra">Index in the extras of the plan.</param>
    private sealed record PartRow(
        string Key, string Quantity, string Text, string Detail, IReadOnlyList<PlanPiece> Pieces, bool CanExpand, bool IsOpen, int? Extra = null, bool IsDevice = false)
    {
        public Visibility ExtraVisibility => Extra is null ? Visibility.Collapsed : Visibility.Visible;

        public Visibility DeviceVisibility => IsDevice ? Visibility.Visible : Visibility.Collapsed;

        public string Name => $"{Quantity} {Text}".Trim();

        public Visibility ExpandVisibility => CanExpand ? Visibility.Visible : Visibility.Collapsed;

        public PackIconKind ExpandIcon => IsOpen ? PackIconKind.ChevronDown : PackIconKind.ChevronRight;

        public string ExpandTip => IsOpen ? L.T("Hide the single parts") : L.T("Show the single parts");
    }

    private sealed record ProblemRow(string Text, PlanSelection Selection, PackIconKind Icon, Brush Brush) : IRow;
}
