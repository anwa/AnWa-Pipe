using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

using AnWaPipe.Core.Checks;
using AnWaPipe.Core.Flow;
using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Planning;
using AnWaPipe.Core.Rooms;

namespace AnWaPipe.Windows;

public enum PlanDirection
{
    /// <summary>The floor plan: X to the right, Y upwards.</summary>
    Top,

    /// <summary>From the front wall: X to the right, Z upwards.</summary>
    Front,

    /// <summary>From the right wall: Y to the right, Z upwards.</summary>
    Side
}

/// <summary>
/// A view of the plan at right angles in which devices, sections and parts are moved with the mouse. A movement is
/// previewed here and becomes one step of the plan when the button is released.
/// </summary>
public sealed class PlanDrawing : FrameworkElement
{
    private const double Margins = 34;
    private const double Snap = 10;

    /// <summary>Distance on the screen in which a connection snaps to a guide.</summary>
    private const double SnapPixels = 8;

    /// <summary>The same in the room, for a drawing of a large pool.</summary>
    private const double LongestSnap = 40;

    private PlanSession? _session;
    private RoomPlan? _preview;
    private Drag? _drag;
    private IReadOnlyList<Guide> _guides = [];
    private bool _roomOnly;

    private PlanDirection _direction;

    public PlanDrawing()
    {
        ClipToBounds = true;
        Focusable = true;
    }

    public PlanDirection Direction
    {
        get => _direction;
        set
        {
            _direction = value;
            InvalidateVisual();
        }
    }

    /// <summary>True to show the room alone, larger than together with the pool.</summary>
    public bool RoomOnly
    {
        get => _roomOnly;
        set
        {
            _roomOnly = value;
            InvalidateVisual();
        }
    }

    private Box3 Shown => RoomOnly ? _session!.Plan.Room.Outside : _session!.Plan.Site;

    private int U => Direction == PlanDirection.Side ? 1 : 0;

    private int V => Direction == PlanDirection.Top ? 1 : 2;

    private double Scale
    {
        get
        {
            Box3 site = Shown;
            Vec3 size = site.Max - site.Min;
            return Math.Max(0.001, Math.Min((ActualWidth - (2 * Margins)) / size[U], (ActualHeight - (2 * Margins)) / size[V]));
        }
    }

    public void Show(PlanSession session)
    {
        _session = session;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawing)
    {
        drawing.DrawRectangle(Resource("AnWaSoft.Brush.PanelBackground"), null, new Rect(RenderSize));
        if (_session is null || ActualWidth < 2 * Margins || ActualHeight < 2 * Margins)
        {
            return;
        }

        RoomPlan plan = _preview ?? _session.Plan;
        DrawRoom(drawing, plan);
        foreach (Device device in ByDepth(plan.Devices))
        {
            DrawDevice(drawing, device);
        }

        foreach (PipeRoute route in plan.Routes)
        {
            DrawRoute(drawing, route);
        }

        foreach (Device device in plan.Devices)
        {
            DrawName(drawing, device);
        }

        DrawFree(drawing, plan);

        DrawPieces(drawing);
        DrawGuides(drawing);
    }

    /// <summary>The pieces that are chosen in the parts list.</summary>
    private void DrawPieces(DrawingContext drawing)
    {
        if (_preview is not null || _session!.Pieces.Count == 0)
        {
            return;
        }

        HashSet<PlanPiece> chosen = [.. _session.Pieces];
        Brush accent = Resource("AnWaSoft.Brush.Accent");
        double thickness = Math.Max(4, 50 * Scale);
        foreach (PlacedPipe pipe in _session.Model.Pipes.Where(p => chosen.Contains(PlanPieces.Of(p))).Select(p => p.Pipe))
        {
            Point[] points = [.. pipe.Line.Select(ToScreen)];
            var pen = new Pen(accent, thickness);
            for (int i = 1; i < points.Length; i++)
            {
                drawing.DrawLine(pen, points[i - 1], points[i]);
            }
        }

        foreach (PlannedFitting fitting in _session.Model.Fittings.Where(f => chosen.Contains(PlanPieces.Of(f))))
        {
            double radius = Math.Max(7, thickness * 0.8);
            drawing.DrawEllipse(accent, new Pen(Brushes.White, 1.5), ToScreen(fitting.Fitting.Placement.Origin), radius, radius);
        }
    }

    /// <summary>A dashed line for every connection that has snapped in, across the whole drawing.</summary>
    private void DrawGuides(DrawingContext drawing)
    {
        var pen = new Pen(Resource("AnWaSoft.Brush.Accent"), 1.5) { DashStyle = DashStyles.Dash };
        foreach (Guide guide in _guides)
        {
            Point at = ToScreen(guide.To);
            (Point from, Point to) = guide.Axis == U ? (new Point(at.X, 0), new Point(at.X, ActualHeight)) : (new Point(0, at.Y), new Point(ActualWidth, at.Y));
            drawing.DrawLine(pen, from, to);
            drawing.DrawEllipse(null, new Pen(pen.Brush, 2), at, 7, 7);
            drawing.DrawEllipse(null, new Pen(pen.Brush, 2), ToScreen(guide.From), 7, 7);
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (_session is null)
        {
            return;
        }

        Focus();
        Point point = e.GetPosition(this);
        if (Find(point) is not { } picked)
        {
            _session.Select(new PlanSelection());
            return;
        }

        bool connecting = _session.ConnectFrom is not null;
        if (!connecting && picked is PlanSelection { Route: not null } clicked && _session.Proposal is null && PieceAt(point, clicked) is { } piece)
        {
            _session.Pick(piece, ToRoom(point));
        }
        else
        {
            _session.Pick(picked, ToRoom(point));
        }

        if (!connecting && picked is PlanSelection selection && (_session.Proposal is null || selection.Device is not null || selection.Route == _session.Proposal.Route.Id))
        {
            _drag = new Drag(point, _session.Plan, selection);
            CaptureMouse();
        }

        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_session is null)
        {
            return;
        }

        Point point = e.GetPosition(this);
        if (_drag is null)
        {
            Cursor = Find(point) switch
            {
                PlanTarget => Cursors.Hand,
                PlanSelection when _session.ConnectFrom is not null => Cursors.Hand,
                PlanSelection => Cursors.SizeAll,
                _ => Cursors.Arrow
            };
            return;
        }

        // A few pixels are still a click.
        if (_preview is null && (point - _drag.Start).Length < 4)
        {
            return;
        }

        double scale = Scale;
        _preview = Move(_drag, (point.X - _drag.Start.X) / scale, (_drag.Start.Y - point.Y) / scale);
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        RoomPlan? moved = _preview;
        int? device = _drag?.Selection.Device;
        ReleaseMouseCapture();
        if (moved is not null && _session!.Proposal is not null && device is int id)
        {
            _session.Adjust(moved.FindDevice(id)!);
        }
        else if (moved is not null)
        {
            // Moving a section of a new pipe run accepts it.
            _session!.Change(moved);
        }
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _drag = null;
        _preview = null;
        _guides = [];
        InvalidateVisual();
    }

    private RoomPlan Move(Drag drag, double du, double dv)
    {
        RoomPlan plan = drag.Plan;
        static double Rounded(double value) => Math.Round(value / Snap) * Snap;
        if (drag.Selection.Device is int id)
        {
            Vec3 position = plan.FindDevice(id)!.Position;
            (plan, _guides) = Alignment.Move(plan, id, position.With(U, position[U] + du).With(V, position[V] + dv), [U, V], Math.Min(SnapPixels / Scale, LongestSnap), Snap);
            return plan;
        }

        if (drag.Selection is not { Route: int run, Section: int section })
        {
            return plan;
        }

        PipeRoute route = plan.FindRoute(run)!;
        if (drag.Selection.Part is int index)
        {
            InlinePart part = route.Parts[index];
            // The movement of the mouse along the pipe as this view shows it.
            Vec3 direction = route.Direction(part.Section);
            double seen = (direction[U] * direction[U]) + (direction[V] * direction[V]);
            double delta = seen < 0.01 ? 0 : ((du * direction[U]) + (dv * direction[V])) / seen * direction[route.Axis(part.Section)];
            return PlanBuilder.MovePart(plan, _session!.Library, run, index, Rounded(part.Coordinate + delta));
        }

        foreach ((int axis, double delta) in new[] { (U, du), (V, dv) })
        {
            // A movement can merge sections; the rest of it then belongs to another section.
            if (plan.FindRoute(run) is { } current && section < current.SectionCount && PlanEditor.CanMove(plan, current, section, axis))
            {
                plan = PlanEditor.MoveSection(plan, run, section, axis, Rounded(route.Points[section][axis] + delta));
            }
        }

        return plan;
    }

    private object? Find(Point point)
    {
        RoomPlan plan = _session!.Plan;
        if (PlanBuilder.FreeConnections(plan, _session.Library).LastOrDefault(f => (Mark(f) - point).Length <= 9) is { } free)
        {
            return free.Target;
        }

        foreach (PipeRoute route in plan.Routes)
        {
            for (int i = 0; i < route.Parts.Count; i++)
            {
                if (route.Parts[i].Section < route.SectionCount && (ToScreen(route.PointAt(route.Parts[i].Section, route.Parts[i].Coordinate)) - point).Length <= 11)
                {
                    return new PlanSelection(Route: route.Id, Section: route.Parts[i].Section, Part: i);
                }
            }
        }

        (PlanSelection Selection, double Distance)? nearest = null;
        double reach = Math.Max(7, 25 * Scale);
        foreach (PipeRoute route in plan.Routes)
        {
            for (int section = 0; section < route.SectionCount; section++)
            {
                double distance = Distance(point, ToScreen(route.Points[section]), ToScreen(route.Points[section + 1]));

                // In front of another one, the section that is selected already keeps the mouse.
                bool selected = _session.Selection.Route == route.Id && _session.Selection.Section == section;
                distance -= selected ? 3 : 0;
                if (distance <= reach && (nearest is null || distance < nearest.Value.Distance))
                {
                    nearest = (new PlanSelection(Route: route.Id, Section: section), distance);
                }
            }
        }

        if (nearest is { } found)
        {
            return found.Selection;
        }

        Device? hit = ByDepth(plan.Devices).LastOrDefault(d => Area(d.Bounds).Contains(point));
        return hit is null ? null : new PlanSelection(Device: hit.Id);
    }

    /// <summary>Devices in the order from the back to the front.</summary>
    private IEnumerable<Device> ByDepth(IEnumerable<Device> devices) => Direction switch
    {
        PlanDirection.Top => devices.OrderBy(d => d.Bounds.Max.Z),
        PlanDirection.Front => devices.OrderByDescending(d => d.Bounds.Min.Y),
        _ => devices.OrderBy(d => d.Bounds.Max.X)
    };

    private void DrawRoom(DrawingContext drawing, RoomPlan plan)
    {
        Room room = plan.Room;
        Box3 site = Shown;
        Brush text = Resource("AnWaSoft.Brush.TextMuted");
        var grid = new Pen(Resource("AnWaSoft.Brush.RowAlternate"), 1);
        Vec3 size = room.Bounds.Max;
        for (double u = Math.Ceiling(site.Min[U] / 500) * 500; u < site.Max[U]; u += 500)
        {
            drawing.DrawLine(grid, ToScreen(u, site.Min[V]), ToScreen(u, site.Max[V]));
        }

        for (double v = Math.Ceiling(site.Min[V] / 500) * 500; v < site.Max[V]; v += 500)
        {
            drawing.DrawLine(grid, ToScreen(site.Min[U], v), ToScreen(site.Max[U], v));
        }

        if (plan.Pool is { } pool)
        {
            DrawPool(drawing, pool);
            drawing.DrawRectangle(null, new Pen(text, 1), Area(room.Outside with { Min = room.Outside.Min.With(2, 0) }));
        }

        drawing.DrawRectangle(null, new Pen(text, 3), new Rect(ToScreen(0, 0), ToScreen(size[U], size[V])));
        var gap = new Pen(Resource("AnWaSoft.Brush.Accent"), 5);
        foreach (Opening opening in room.Openings)
        {
            (Vec3 low, Vec3 high) = opening.Corners(room);
            Point a = ToScreen(low);
            Point b = ToScreen(high);
            if (Math.Abs(a.X - b.X) < 0.5 || Math.Abs(a.Y - b.Y) < 0.5)
            {
                drawing.DrawLine(gap, a, b);
            }
            else
            {
                drawing.DrawRectangle(null, new Pen(Resource("AnWaSoft.Brush.Accent"), 1) { DashStyle = DashStyles.Dash }, new Rect(a, b));
            }
        }

        string[] axes = ["X", "Y", "Z"];
        FormattedText width = Text($"{axes[U]}  {size[U].ToString("0.#", L.Culture)} mm", text);
        FormattedText height = Text($"{axes[V]}  {size[V].ToString("0.#", L.Culture)} mm", text);
        Point corner = ToScreen(0, 0);
        drawing.DrawText(width, new Point(ToScreen(size[U] / 2, 0).X - (width.Width / 2), corner.Y + 8));
        Point side = ToScreen(size[U], size[V] / 2) + new Vector(8, 0);
        drawing.PushTransform(new RotateTransform(-90, side.X, side.Y));
        drawing.DrawText(height, new Point(side.X - (height.Width / 2), side.Y));
        drawing.Pop();
    }

    private void DrawPool(DrawingContext drawing, Pool pool)
    {
        var fill = new SolidColorBrush(Color.FromArgb(0x38, 0x3A, 0x8F, 0xB7));
        var pen = new Pen(new SolidColorBrush(Color.FromRgb(0x3A, 0x8F, 0xB7)), 2);
        Rect area = Area(pool.Bounds);
        if (pool.Shape == PoolShape.Round && Direction == PlanDirection.Top)
        {
            double radius = Math.Min(area.Width, area.Height) / 2;
            drawing.DrawEllipse(fill, pen, area.Location + ((area.BottomRight - area.TopLeft) / 2), radius, radius);
        }
        else
        {
            drawing.DrawRectangle(fill, pen, area);
        }

        if (pool.HasSupports)
        {
            var dashed = new Pen(pen.Brush, 1) { DashStyle = DashStyles.Dash };
            Rect foot = Area(pool.Footprint);
            if (Direction == PlanDirection.Top)
            {
                drawing.DrawRectangle(null, dashed, foot);
            }
            else
            {
                // The supports lean from the rim to the ground.
                drawing.DrawLine(dashed, new Point(area.Left, area.Top), new Point(foot.Left, foot.Bottom));
                drawing.DrawLine(dashed, new Point(area.Right, area.Top), new Point(foot.Right, foot.Bottom));
            }
        }

        FormattedText name = Text(L.T("Pool"), pen.Brush);
        drawing.DrawText(name, area.Location + new Vector(8, 6));
    }

    private void DrawDevice(DrawingContext drawing, Device device)
    {
        bool selected = _session!.Selection.Device == device.Id;
        bool free = device.Shape == DeviceShape.FreeSpace;
        Brush fill = new SolidColorBrush(free ? Color.FromArgb(0x30, 0xD9, 0x82, 0x2B) : Color.FromArgb(0x90, 0x7F, 0x9C, 0xBF));
        var pen = new Pen(selected ? Resource("AnWaSoft.Brush.Accent") : Resource("AnWaSoft.Brush.TextMuted"), selected ? 2.5 : 1);
        if (free)
        {
            pen.DashStyle = DashStyles.Dash;
        }

        IReadOnlyList<Box3> boxes = device.Boxes;
        Rect area = Area(boxes[0]);
        if (device.Bodies is not null)
        {
            // Axis of the view: a cylinder along it and every ball look round.
            int depth = 3 - U - V;
            for (int i = 0; i < boxes.Count; i++)
            {
                DeviceBody body = device.Bodies[i];
                Rect part = Area(boxes[i]);
                bool round = body.Shape == BodyShape.Ball || (body.Shape == BodyShape.Cylinder && device.Placement.Direction(Vec3.Along(body.Axis)).MainAxis() == depth);
                double radius = round ? Math.Min(part.Width, part.Height) / 2 : 0;
                drawing.DrawRoundedRectangle(fill, pen, part, radius, radius);
            }

            boxes = [];
        }
        else if (device.Shape == DeviceShape.Cylinder && Direction == PlanDirection.Top)
        {
            double radius = Math.Min(area.Width, area.Height) / 2;
            drawing.DrawEllipse(fill, pen, area.Location + ((area.BottomRight - area.TopLeft) / 2), radius, radius);
        }
        else
        {
            drawing.DrawRectangle(fill, pen, area);
        }

        foreach (Box3 head in boxes.Skip(1))
        {
            Rect part = Area(head);
            double round = Direction == PlanDirection.Top ? part.Width / 2 : 0;
            drawing.DrawRoundedRectangle(fill, pen, part, round, round);
        }

        if (selected)
        {
            // The space for maintenance is only shown while its device is selected.
            foreach (Box3 space in PlanCheck.Spaces(device))
            {
                drawing.DrawRectangle(
                    new SolidColorBrush(Color.FromArgb(0x30, 0xD9, 0x82, 0x2B)),
                    new Pen(Resource("AnWaSoft.Brush.TextMuted"), 1) { DashStyle = DashStyles.Dash },
                    Area(space));
            }
        }
    }

    /// <summary>The name lies on a light plate above everything else.</summary>
    private void DrawName(DrawingContext drawing, Device device)
    {
        Rect area = Area(device.Bodies is null ? device.Boxes[0] : device.Bounds);
        FormattedText name = Text(device.Name, (Brush)FindResource("MaterialDesign.Brush.Foreground"));
        double x = Math.Clamp(area.X + ((area.Width - name.Width) / 2), 2, Math.Max(2, ActualWidth - name.Width - 2));
        double y = area.Height > name.Height + 4 ? area.Y + ((area.Height - name.Height) / 2) : area.Y - name.Height - 2;
        drawing.PushOpacity(0.8);
        drawing.DrawRoundedRectangle(Resource("AnWaSoft.Brush.PanelBackground"), null, new Rect(x - 3, y - 1, name.Width + 6, name.Height + 2), 3, 3);
        drawing.Pop();
        drawing.DrawText(name, new Point(x, y));
    }

    private void DrawFree(DrawingContext drawing, RoomPlan plan)
    {
        foreach (FreeConnection free in PlanBuilder.FreeConnections(plan, _session!.Library))
        {
            Point mark = Mark(free);
            bool active = _session.ConnectFrom == free.Target;
            Brush brush = active ? Resource("AnWaSoft.Brush.Accent") : Resource("AnWaSoft.Brush.Status.Ok");
            drawing.DrawLine(new Pen(brush, 3), ToScreen(free.Point), mark);
            drawing.DrawEllipse(brush, new Pen(Brushes.White, 1.5), mark, 6, 6);
        }
    }

    private void DrawRoute(DrawingContext drawing, PipeRoute route)
    {
        PlanSelection selection = _session!.Selection;
        double thickness = Math.Max(4, 50 * Scale);
        foreach ((Vec3 from, Vec3 to, int section) in route.Course())
        {
            Point a = ToScreen(from);
            Point b = ToScreen(to);
            bool wrong = _preview is null && _session.Model.Problems.Any(p => p.IsError && p.Route == route.Id && (p.Section is null || p.Section == section));
            bool selected = selection.Route == route.Id && selection.Section == section && _session.Pieces.Count == 0;
            Brush brush = wrong ? Resource("AnWaSoft.Brush.Status.Error")
                : selected ? Resource("AnWaSoft.Brush.Accent")
                : selection.Route == route.Id ? new SolidColorBrush(Color.FromRgb(0xA8, 0x7A, 0x3A))
                : Resource("AnWaSoft.Brush.TextMuted");
            if ((b - a).Length < 1 && (to - from).MainAxis() is int axis && axis != U && axis != V)
            {
                drawing.DrawEllipse(brush, new Pen(Brushes.White, 1), a, thickness * 0.75, thickness * 0.75);
            }
            else
            {
                drawing.DrawLine(new Pen(brush, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, a, b);
            }
        }

        if (_preview is null)
        {
            DrawFlow(drawing, route);
        }

        for (int i = 0; i < route.Parts.Count; i++)
        {
            InlinePart part = route.Parts[i];
            if (part.Section >= route.SectionCount)
            {
                continue;
            }

            Point centre = ToScreen(route.PointAt(part.Section, part.Coordinate));
            bool selected = selection.Route == route.Id && selection.Part == i;
            drawing.DrawRectangle(
                part.IsClosed ? Resource("AnWaSoft.Brush.PanelBackground") : selected ? Resource("AnWaSoft.Brush.Accent") : Resource("AnWaSoft.Brush.Primary"),
                part.IsClosed ? new Pen(selected ? Resource("AnWaSoft.Brush.Accent") : Resource("AnWaSoft.Brush.Primary"), 3) : new Pen(Brushes.White, 1.5),
                new Rect(centre.X - 8, centre.Y - 8, 16, 16));
        }
    }

    /// <summary>An arrow in the direction of the water between the ends and tees of every section that is long enough.</summary>
    private void DrawFlow(DrawingContext drawing, PipeRoute route)
    {
        const double Size = 7;
        const double Shortest = 60;
        foreach (RunFlow run in _session!.Check.Flow.Runs.Where(r => r.Route == route.Id && r.Velocity >= 0.01))
        {
            // A section with a tee belongs to two stretches; the arrow is only drawn where the direction is clear.
            for (int section = run.FirstSection; section <= run.LastSection; section++)
            {
                Point a = ToScreen(route.Points[section]);
                Point b = ToScreen(route.Points[section + 1]);
                Vector line = b - a;
                if (line.Length < Shortest || _session.Check.Flow.Runs.Any(r => r.Route == route.Id && r.FirstSection <= section && r.LastSection >= section && Math.Sign(r.Flow) != Math.Sign(run.Flow)))
                {
                    continue;
                }

                line.Normalize();
                line *= Math.Sign(run.Flow);
                var across = new Vector(-line.Y, line.X);
                Point tip = a + ((b - a) * 0.35) + (line * Size);
                var arrow = new StreamGeometry();
                using (StreamGeometryContext context = arrow.Open())
                {
                    context.BeginFigure(tip, true, true);
                    context.LineTo(tip - (line * 2 * Size) + (across * Size), true, false);
                    context.LineTo(tip - (line * 2 * Size) - (across * Size), true, false);
                }

                drawing.DrawGeometry(new SolidColorBrush(Color.FromRgb(0x3A, 0x8F, 0xB7)), new Pen(Brushes.White, 1), arrow);
            }
        }
    }

    private Point Mark(FreeConnection free) => ToScreen(free.Point) + new Vector(free.Direction[U] * 14, -free.Direction[V] * 14);

    /// <summary>The single pipe or fitting under the mouse in a run that was clicked.</summary>
    private PlanPiece? PieceAt(Point point, PlanSelection clicked)
    {
        PlanModel model = _session!.Model;
        PlannedFitting[] fittings = [.. model.Fittings.Where(f => f.Route == clicked.Route && (clicked.Part is null || f.InlinePart == clicked.Part))];
        PlannedFitting? fitting = fittings.MinBy(f => (ToScreen(f.Fitting.Placement.Origin) - point).Length);
        if (fitting is not null && (clicked.Part is not null || (ToScreen(fitting.Fitting.Placement.Origin) - point).Length <= Math.Max(6, 45 * Scale)))
        {
            return PlanPieces.Of(fitting);
        }

        PlannedPipe? pipe = model.Pipes.Where(p => p.Route == clicked.Route).MinBy(Away);
        return pipe is null ? null : PlanPieces.Of(pipe);

        double Away(PlannedPipe p)
        {
            Point[] line = [.. p.Pipe.Line.Select(ToScreen)];
            return Enumerable.Range(1, line.Length - 1).Min(i => Distance(point, line[i - 1], line[i]));
        }
    }

    private Point ToScreen(Vec3 point) => ToScreen(point[U], point[V]);

    private Point ToScreen(double u, double v)
    {
        Box3 site = Shown;
        Vec3 size = site.Max - site.Min;
        double scale = Scale;
        return new Point(((ActualWidth - (size[U] * scale)) / 2) + ((u - site.Min[U]) * scale), ((ActualHeight + (size[V] * scale)) / 2) - ((v - site.Min[V]) * scale));
    }

    /// <summary>A place in the drawing; its depth is not a number.</summary>
    private Vec3 ToRoom(Point point)
    {
        Point zero = ToScreen(0, 0);
        double scale = Scale;
        return new Vec3(double.NaN, double.NaN, double.NaN).With(U, (point.X - zero.X) / scale).With(V, (zero.Y - point.Y) / scale);
    }

    private Rect Area(Box3 box) => new(ToScreen(box.Min), ToScreen(box.Max));

    private static double Distance(Point point, Point a, Point b)
    {
        Vector line = b - a;
        double part = line.LengthSquared < 1e-6 ? 0 : Math.Clamp((point - a) * line / line.LengthSquared, 0, 1);
        return (point - (a + (line * part))).Length;
    }

    private FormattedText Text(string text, Brush brush) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 12, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    private Brush Resource(string key) => (Brush)FindResource(key);

    private sealed record Drag(Point Start, RoomPlan Plan, PlanSelection Selection);
}
