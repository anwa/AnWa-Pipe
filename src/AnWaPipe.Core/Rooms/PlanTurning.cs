using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Localization;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Planning;

namespace AnWaPipe.Core.Rooms;

/// <summary>A way to bring a pipe to the wall that its clip is screwed to.</summary>
/// <param name="Devices">The devices that move; empty when only pipes move.</param>
/// <param name="Movement">What moves, and how far.</param>
/// <param name="Plan">The plan afterwards.</param>
public sealed record ClipOffer(IReadOnlyList<int> Devices, Vec3 Movement, RoomPlan Plan);

/// <summary>Turns fittings around their pipes and screws clips to the faces of the room.</summary>
public static partial class PlanBuilder
{
    /// <summary>The step in which fittings are usually turned, in degrees.</summary>
    public const double TurnStep = 15;

    /// <summary>
    /// The angle of a fitting around the pipe that holds it, from 0 to 360°. 0 is upwards, or to the front at a vertical
    /// pipe; it grows clockwise, seen from the pipe towards the fitting. Null for a piece that has no such angle.
    /// </summary>
    public static double? AngleOf(RoomPlan plan, PlanPiece piece)
    {
        if (piece.IsPipe || plan.FindRoute(piece.Route) is not { } route)
        {
            return null;
        }

        if (piece.InlinePart is int index && index < route.Parts.Count)
        {
            InlinePart part = route.Parts[index];
            return InlinePart.AngleOf(route.Direction(part.Section), part.UpIn(route));
        }

        if (BranchAt(plan, piece) is { } branch)
        {
            // A tee whose run is free at both ends hangs on the pipe in its branch.
            Vec3 along = route.Direction(branch.End.Section);
            return IsLoose(route) ? InlinePart.AngleOf(-branch.End.Direction, along) : InlinePart.AngleOf(along, branch.End.Direction);
        }

        return CornerAt(route, piece) is int corner ? InlinePart.AngleOf(Before(route, corner), Across(route, corner)) : null;
    }

    /// <summary>True for a fitting that can be turned now. An elbow between two connected ends is held by both of them.</summary>
    public static bool CanTurn(RoomPlan plan, PlanPiece piece) =>
        AngleOf(plan, piece) is not null && (piece.InlinePart is not null || BranchAt(plan, piece) is not null || plan.FindRoute(piece.Route)!.HasOpenEnd);

    /// <summary>
    /// Turns a fitting around its pipe. What follows up to the open end turns along; a branch that is connected at its
    /// other end gets a new course.
    /// </summary>
    /// <param name="angle">The new angle as <see cref="AngleOf"/> counts it.</param>
    /// <exception cref="PlanException">The fitting is held at both sides, or its branch has no course at this angle.</exception>
    public static RoomPlan Turn(RoomPlan plan, PlanPiece piece, double angle)
    {
        if (!double.IsFinite(angle) || AngleOf(plan, piece) is not double old)
        {
            throw new PlanException(L.T("This part cannot be turned around its pipe."));
        }

        PipeRoute route = plan.FindRoute(piece.Route)!;
        double turn = Math.Round((((angle - old) % 360) + 360) % 360, 9);
        if (turn is 0 or 360)
        {
            return plan;
        }

        if (piece.InlinePart is int index)
        {
            InlinePart part = route.Parts[index];
            Vec3 direction = route.Direction(part.Section);
            return PlanEditor.UpdatePart(plan, route.Id, index, part.Towards(direction, Rotation.Around(direction, turn).Apply(part.UpIn(route))) with { FixedTo = null });
        }

        if (BranchAt(plan, piece) is { } branch)
        {
            if (IsLoose(route))
            {
                Vec3 tee = plan.Locate(branch.End)!.Value.Point;
                return PlanEditor.Reattach(RouteChain.Turn(plan, route, 0, Rotation.Around(-branch.End.Direction, turn), tee, tee));
            }

            Vec3 direction = Rotation.Around(route.Direction(branch.End.Section), turn).Apply(branch.End.Direction).Snapped();
            return TurnBranch(plan, branch.Branch, branch.AtStart, branch.End with { Direction = direction });
        }

        if (!route.HasOpenEnd)
        {
            throw new PlanException(L.F($"{route.Name} is connected at both ends, so they decide the angle of this elbow. Take out a pipe behind it first, turn the elbow and connect the pipe again."));
        }

        int corner = CornerAt(route, piece)!.Value;
        if (route.End is OpenEnd)
        {
            return PlanEditor.Reattach(RouteChain.Turn(plan, route, corner, Rotation.Around(route.Direction(corner - 1), turn), route.Points[corner], route.Points[corner]));
        }

        plan = RouteChain.Reverse(plan, route.Id);
        PipeRoute reversed = plan.FindRoute(route.Id)!;
        corner = reversed.SectionCount - corner;
        plan = RouteChain.Turn(plan, reversed, corner, Rotation.Around(reversed.Direction(corner - 1), turn), reversed.Points[corner], reversed.Points[corner]);
        return PlanEditor.Reattach(RouteChain.Reverse(plan, route.Id));
    }

    private static RoomPlan TurnBranch(RoomPlan plan, PipeRoute branch, bool atStart, BranchEnd end)
    {
        PipeRoute turned = atStart ? branch with { Start = end } : branch with { End = end };
        if (branch.HasOpenEnd)
        {
            return PlanEditor.Reattach(PlanEditor.Replace(plan, turned));
        }

        (IReadOnlyList<Vec3> points, double cost) = PlanEditor.CourseOf(plan, turned);
        return cost < RouteFinder.ShortCost
            ? PlanEditor.WithNewCourse(plan, turned, points)
            : throw new PlanException(L.F($"With this angle there is no course for {branch.Name} to its other end. Take out a pipe of it first."));
    }

    /// <summary>The corner of a run with this elbow, or null for another piece and for the elbows of a diagonal.</summary>
    private static int? CornerAt(PipeRoute route, PlanPiece piece)
    {
        int corner = Enumerable.Range(1, Math.Max(0, route.Points.Count - 2)).FirstOrDefault(i => (route.Points[i] - piece.Place).Length < 0.02);
        return corner == 0 || route.Hose is not null || route.Setback(corner) > 0 ? null : corner;
    }

    /// <summary>The direction from the pipe that holds an elbow towards it.</summary>
    private static Vec3 Before(PipeRoute route, int corner) => IsHeldAtEnd(route) ? -route.Direction(corner) : route.Direction(corner - 1);

    private static Vec3 Across(PipeRoute route, int corner)
    {
        Vec3 onwards = IsHeldAtEnd(route) ? -route.Direction(corner - 1) : route.Direction(corner);
        return onwards.Across(Before(route, corner)).Normalized();
    }

    private static bool IsLoose(PipeRoute route) => route is { Start: OpenEnd, End: OpenEnd };

    private static bool IsHeldAtEnd(PipeRoute route) => route.Start is OpenEnd && route.End is not OpenEnd;

    /// <summary>The faces of the room that a clip can be screwed to, because the pipe is parallel to them, the nearest one first.</summary>
    /// <returns>The faces with the distance that the pipe would have to move towards them.</returns>
    public static IReadOnlyList<(Surface Surface, double Distance)> SurfacesFor(RoomPlan plan, PartLibrary library, int route, int index)
    {
        PipeRoute run = plan.FindRoute(route)!;
        InlinePart clip = run.Parts[index];
        Vec3 point = run.PointAt(clip.Section, clip.Coordinate);
        if (!plan.Room.Bounds.Contains(Box3.Around(point, point)) || run.Hose is not null)
        {
            return [];
        }

        double foot = PlanParts.Foot(library[clip.PartId]);
        return [.. Surfaces.All.Where(s => IsParallel(run, clip, s)).Select(s => (s, s.Distance(plan.Room, point) - foot)).OrderBy(s => Math.Abs(s.Item2))];
    }

    private static bool IsParallel(PipeRoute route, InlinePart clip, Surface surface) => Math.Abs(route.Direction(clip.Section).Dot(surface.Normal())) < 1e-6;

    /// <summary>
    /// The ways to screw a clip to a face of the room with its foot on the face. When the pipe can move there, this is the
    /// only one; otherwise the devices at its ends have to move, and the user chooses which.
    /// </summary>
    /// <exception cref="PlanException">The pipe is not parallel to the face, or it cannot get there.</exception>
    public static IReadOnlyList<ClipOffer> ClipOffers(RoomPlan plan, PartLibrary library, int route, int index, Surface surface)
    {
        PipeRoute run = plan.FindRoute(route)!;
        InlinePart clip = run.Parts[index];
        if (library[clip.PartId].Data.Kind != PartKind.PipeClip)
        {
            throw new PlanException(L.T("Only a pipe clip can be screwed to a wall."));
        }

        if (!IsParallel(run, clip, surface))
        {
            throw new PlanException(L.F($"The pipe is not parallel to this face of the room ({surface.Name()})."));
        }

        Vec3 normal = surface.Normal();
        plan = PlanEditor.UpdatePart(plan, route, index, clip.Towards(run.Direction(clip.Section), normal) with { FixedTo = surface });
        Vec3 way = normal * -Gap(plan)!.Value;
        if (way.Length <= 0.01)
        {
            return [new ClipOffer([], Vec3.Zero, plan)];
        }

        int problems = Errors(plan);
        if (WithPipe(plan) is { } moved && Reaches(moved))
        {
            return [new ClipOffer([], way, moved)];
        }

        // One device after the other, then both together.
        int[] ends = [.. new[] { run.Start, run.End }.OfType<PortEnd>().Select(e => e.Device).Distinct().Where(d => plan.FindDevice(d)!.Mount is null)];
        List<ClipOffer> offers = [];
        foreach (int[] devices in ends.Select(e => new[] { e }).Concat(ends.Length > 1 ? [ends] : []))
        {
            RoomPlan next = devices.Aggregate(plan, (p, id) => PlanEditor.MoveDevice(p, id, p.FindDevice(id)!.Position + way));
            if (offers.Count == 0 || devices.Length == 1)
            {
                next = Gap(next) is double left && Math.Abs(left) <= 0.01 ? next : WithPipe(next) ?? next;
                if (Reaches(next))
                {
                    offers.Add(new ClipOffer(devices, way, next));
                }
            }
        }

        return offers.Count > 0 ? offers : throw new PlanException(L.F($"The pipe cannot get to this face of the room ({surface.Name()}): {Math.Ceiling(way.Length)} mm are missing, and its connections hold it. Move the connected devices or lead the pipe to the wall with elbows."));

        double? Gap(RoomPlan p) => p.FindRoute(route) is { } r && index < r.Parts.Count && IsParallel(r, r.Parts[index], surface)
            ? surface.Distance(p.Room, r.PointAt(r.Parts[index].Section, r.Parts[index].Coordinate)) - PlanParts.Foot(library[clip.PartId]) : null;

        RoomPlan? WithPipe(RoomPlan p)
        {
            PipeRoute r = p.FindRoute(route)!;
            int section = r.Parts[index].Section;
            int axis = normal.MainAxis();
            return Gap(p) is double gap && PlanEditor.CanMove(p, r, section, axis) ? PlanEditor.MoveSection(p, route, section, axis, r.Points[section][axis] - (normal[axis] * gap)) : null;
        }

        bool Reaches(RoomPlan p) => Gap(p) is double gap && Math.Abs(gap) <= PlanParts.ClipTolerance && Errors(p) <= problems;

        int Errors(RoomPlan p) => PlanModel.Create(p, library).Problems.Count(e => e.IsError);
    }

    /// <summary>Takes a clip off its wall. The pipe stays where it is.</summary>
    public static RoomPlan Loosen(RoomPlan plan, int route, int index) =>
        PlanEditor.UpdatePart(plan, route, index, plan.FindRoute(route)!.Parts[index] with { FixedTo = null });
}
