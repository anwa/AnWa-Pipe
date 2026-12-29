using System.Windows;

using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Rooms;

namespace AnWaPipe.Windows;

/// <summary>The camera of a 3D view as it was when the mouse was pressed.</summary>
/// <param name="Focus">Distance of the picture in pixels, so that sizes on the screen are sizes divided by the depth.</param>
public sealed record SceneCamera(Vec3 Position, Vec3 Forward, Vec3 Right, Vec3 Up, double Focus, Point Middle)
{
    public static SceneCamera Of(HelixToolkit.Wpf.SharpDX.PerspectiveCamera camera, double width, double height)
    {
        Vec3 forward = new Vec3(camera.LookDirection.X, camera.LookDirection.Y, camera.LookDirection.Z).Normalized();
        Vec3 right = forward.Cross(new Vec3(camera.UpDirection.X, camera.UpDirection.Y, camera.UpDirection.Z)).Normalized();

        // The field of view is the vertical one.
        return new SceneCamera(
            new Vec3(camera.Position.X, camera.Position.Y, camera.Position.Z), forward, right, right.Cross(forward),
            height / 2 / Math.Tan(double.DegreesToRadians(camera.FieldOfView / 2)), new Point(width / 2, height / 2));
    }

    /// <summary>The direction in which a point of the picture lies.</summary>
    public Vec3 Ray(Point point) => ((Forward * Focus) + (Right * (point.X - Middle.X)) - (Up * (point.Y - Middle.Y))).Normalized();

    /// <summary>How a movement of one millimetre at a place looks on the screen, in pixels.</summary>
    public Vector OnScreen(Vec3 place, Vec3 direction)
    {
        Vec3 way = place - Position;
        double depth = way.Dot(Forward);
        double deeper = direction.Dot(Forward) / depth;
        return new Vector(direction.Dot(Right) - (way.Dot(Right) * deeper), -direction.Dot(Up) + (way.Dot(Up) * deeper)) * (Focus / depth);
    }
}

/// <summary>
/// A movement with the mouse in the 3D view. A device slides over the floor, with Shift it moves up and down.
/// Everything else moves along the axis that fits best to the way of the mouse.
/// </summary>
internal sealed class SceneDrag(PlanSession session, DragGrip grip, SceneCamera camera, Vec3 place, Point start)
{
    private const double SnapPixels = 8;
    private const double LongestSnap = 40;

    /// <summary>Seen from the side, a movement over the floor would jump.</summary>
    private const double FlatView = 0.25;

    private readonly IReadOnlyList<int> _axes = PlanMover.Axes(session.Plan, grip);

    public void Move(Point mouse, bool upwards)
    {
        Vec3 ray = camera.Ray(mouse);
        if (upwards && _axes.Contains(2))
        {
            Along(2, ray);
        }
        else if (grip.Device is not null && _axes.Contains(0) && _axes.Contains(1) && Math.Abs(camera.Forward.Z) > FlatView)
        {
            double distance = (place.Z - camera.Position.Z) / ray.Z;
            if (distance > 0 && double.IsFinite(distance))
            {
                Vec3 by = camera.Position + (ray * distance) - place;
                Show(by, [0, 1], Math.Min(camera.OnScreen(place, Vec3.UnitX).Length, camera.OnScreen(place, Vec3.UnitY).Length));
            }
        }
        else if (_axes.Count > 0)
        {
            Vector way = mouse - start;
            int[] visible = [.. _axes.Where(a => (Direction(a) is var seen) && seen.Length > 0.01)];
            if (visible.Length > 0)
            {
                Along(visible.MaxBy(a => Math.Abs(way * Direction(a)) / Direction(a).Length), ray);
            }
        }
    }

    public void End(bool accept) => session.EndMove(grip, accept);

    private Vector Direction(int axis) => camera.OnScreen(place, Vec3.Along(axis));

    /// <summary>To the place on the axis that is nearest to the ray through the mouse.</summary>
    private void Along(int axis, Vec3 ray)
    {
        Vec3 direction = Vec3.Along(axis);
        double angle = direction.Dot(ray);
        if (Math.Abs(angle) > 0.99)
        {
            return;
        }

        Vec3 way = place - camera.Position;
        double distance = ((angle * ray.Dot(way)) - direction.Dot(way)) / (1 - (angle * angle));
        Show(direction * distance, [axis], Direction(axis).Length);
    }

    private void Show(Vec3 by, IReadOnlyList<int> axes, double pixels) => session.Move(grip, by, axes, Math.Min(SnapPixels / Math.Max(pixels, 1e-6), LongestSnap));
}
