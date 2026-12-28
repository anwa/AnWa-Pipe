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
    private SceneContent? _content;

    public PartScene()
    {
        InitializeComponent();
        Viewport.SizeChanged += OnFirstSize;
    }

    /// <summary>An element with a <see cref="FrameworkElement.Tag"/> was clicked; the point is the place on it.</summary>
    public event Action<object, Point3D>? Picked;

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
            Picked(((Element3D)hit.ModelHit!).Tag, new Point3D(hit.PointHit.X, hit.PointHit.Y, hit.PointHit.Z));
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
