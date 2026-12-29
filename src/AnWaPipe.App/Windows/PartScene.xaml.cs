using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;

using HelixToolkit.SharpDX;
using HelixToolkit.Wpf.SharpDX;

using HitTestResult = HelixToolkit.SharpDX.HitTestResult;

namespace AnWaPipe.Windows;

/// <summary>What a 3D view shows and the sphere that encloses it.</summary>
public sealed record SceneContent(IReadOnlyList<Element3D> Elements, Point3D Centre, double Radius);

/// <summary>The 3D view of a part or a pipe run.</summary>
public partial class PartScene : UserControl
{
    /// <summary>The corner at the lower right with the cube that turns the view; a click on it chooses nothing.</summary>
    private const double ViewCubeWidth = 140;
    private const double ViewCubeHeight = 110;

    private SceneContent? _content;

    /// <summary>Where the mouse was pressed on something that can be moved.</summary>
    private Point? _held;
    private bool _dragging;

    public PartScene()
    {
        InitializeComponent();
        Viewport.SizeChanged += OnFirstSize;
    }

    /// <summary>An element with a <see cref="FrameworkElement.Tag"/> was clicked; the point is the place on it.</summary>
    public event Action<object, Point3D>? Picked;

    /// <summary>A click hit nothing that can be chosen.</summary>
    public event Action? Missed;

    /// <summary>Asked before <see cref="Picked"/>: true when the mouse can move what was clicked.</summary>
    public Func<object, Point3D, Point, SceneCamera, bool>? Grabbed { get; set; }

    /// <summary>The mouse moves what it holds; false when that is fixed.</summary>
    public Func<Point, bool>? Dragged { get; set; }

    /// <summary>The mouse has let go; false when the movement was given up.</summary>
    public event Action<bool>? Dropped;

    /// <summary>Starts the 3D view. The effects manager is shared by all views of a window, which disposes it.</summary>
    public void Start(IEffectsManager effects) => Viewport.EffectsManager = effects;

    /// <summary>The parts are nearly black, so the dark theme needs a lighter background than its panels.</summary>
    public void ApplyTheme(bool dark) =>
        Viewport.BackgroundColor = dark ? Color.FromRgb(0x6B, 0x72, 0x80) : ((SolidColorBrush)FindResource("AnWaSoft.Brush.PanelBackground")).Color;

    /// <param name="keepView">True to leave the camera where the user has put it.</param>
    public void Show(SceneContent content, bool keepView = false)
    {
        _content = content;
        Scene.Children.Clear();
        foreach (Element3D element in content.Elements)
        {
            Scene.Children.Add(element);
        }

        bool empty = content.Elements.Count == 0;
        Viewport.Visibility = empty ? Visibility.Hidden : Visibility.Visible;
        EmptyText.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        if (!keepView)
        {
            FitView(0);
        }
    }

    private void OnClick(object sender, MouseButtonEventArgs e)
    {
        if (Picked is null)
        {
            return;
        }

        HitTestResult? hit = Viewport.FindHits(e.GetPosition(Viewport)).Where(h => h.ModelHit is Element3D { Tag: not null }).MinBy(h => h.Distance);
        if (hit is not null)
        {
            object tag = ((Element3D)hit.ModelHit!).Tag;
            var place = new Point3D(hit.PointHit.X, hit.PointHit.Y, hit.PointHit.Z);
            Point mouse = e.GetPosition(Viewport);
            bool held = Viewport.Camera is HelixToolkit.Wpf.SharpDX.PerspectiveCamera camera
                && Grabbed?.Invoke(tag, place, mouse, SceneCamera.Of(camera, Viewport.ActualWidth, Viewport.ActualHeight)) == true;
            Picked(tag, place);
            if (held)
            {
                _held = mouse;
                CaptureMouse();
            }
        }
        else if (e.GetPosition(Viewport) is var free && (free.X < Viewport.ActualWidth - ViewCubeWidth || free.Y < Viewport.ActualHeight - ViewCubeHeight))
        {
            Missed?.Invoke();
        }
    }

    protected override void OnPreviewMouseMove(MouseEventArgs e)
    {
        base.OnPreviewMouseMove(e);
        Point mouse = e.GetPosition(Viewport);

        // A few pixels are still a click.
        if (_held is { } start && (_dragging || (mouse - start).Length >= 4))
        {
            _dragging = true;
            Cursor = Dragged?.Invoke(mouse) == false ? Cursors.No : Cursors.SizeAll;
            e.Handled = true;
        }
    }

    protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonUp(e);
        Release(true);
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (ReferenceEquals(e.OriginalSource, this))
        {
            Release(false);
        }
    }

    /// <summary>Puts back what the mouse moves.</summary>
    public void CancelDrag() => Release(false);

    private void Release(bool accept)
    {
        if (_held is null)
        {
            return;
        }

        bool dragged = _dragging;
        _held = null;
        _dragging = false;
        ClearValue(CursorProperty);
        ReleaseMouseCapture();
        if (dragged)
        {
            Dropped?.Invoke(accept);
        }
    }

    private void OnFirstSize(object sender, SizeChangedEventArgs e)
    {
        Viewport.SizeChanged -= OnFirstSize;
        FitView(0);
    }

    private void OnFitView(object sender, RoutedEventArgs e) => FitView(300);

    /// <summary>
    /// Shows everything from the current direction. ZoomExtents of the 3D view is not used, because it gave a wrong
    /// distance directly after the window was loaded.
    /// </summary>
    private void FitView(double milliseconds)
    {
        if (_content is not { Radius: > 0 } content || Viewport.Camera is not HelixToolkit.Wpf.SharpDX.PerspectiveCamera camera || Viewport.ActualHeight <= 0)
        {
            return;
        }

        // The field of view is the vertical one.
        double narrowSide = Math.Min(1, Viewport.ActualWidth / Viewport.ActualHeight) * Math.Tan(double.DegreesToRadians(camera.FieldOfView / 2));
        Vector3D direction = camera.LookDirection;
        direction.Normalize();
        direction *= content.Radius / Math.Sin(Math.Atan(narrowSide));
        camera.AnimateTo(content.Centre - direction, direction, new Vector3D(0, 0, 1), milliseconds);
    }
}
