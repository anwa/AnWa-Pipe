using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Localization;

namespace AnWaPipe.Core.Rooms;

/// <summary>Where a pipe run is cut, and what it ends with there.</summary>
internal sealed record RouteCut(int Section, Vec3 Point, OpenEndKind Kind);

/// <summary>
/// Joins, divides, turns and moves whole pipe runs. Parts, 45° elbows and the branches of other runs keep their place
/// in the room or move with their pipe.
/// </summary>
internal static class RouteChain
{
    /// <summary>The same run in the other direction. Nothing moves in the room.</summary>
    public static RoomPlan Reverse(RoomPlan plan, int id)
    {
        PipeRoute route = plan.FindRoute(id)!;
        int last = route.SectionCount - 1;
        PipeRoute reversed = route with
        {
            Start = route.End,
            End = route.Start,
            Points = [.. route.Points.Reverse()],
            Parts = [.. route.Parts.Select(p => p with { Section = last - p.Section, Reversed = !p.Reversed })],
            Bevels = route.Bevels is null ? null : [.. route.Bevels.Select(b => b with { Corner = route.SectionCount - b.Corner })],
            Hose = route.Hose is { } hose ? hose with { ClampStart = hose.ClampEnd, ClampEnd = hose.ClampStart } : null
        };
        return WithBranches(PlanEditor.Replace(plan, reversed), id, b => b with { Section = last - b.Section });
    }

    /// <summary>Joins two runs at open ends in the same point. The result keeps the id, name and direction of the first run.</summary>
    /// <exception cref="PlanException">One run branches off from the other.</exception>
    public static RoomPlan Join(RoomPlan plan, OpenTarget first, OpenTarget second)
    {
        if (first.AtStart)
        {
            plan = Join(Reverse(plan, first.Route), first with { AtStart = false }, second);
            return Reverse(plan, first.Route);
        }

        if (!second.AtStart)
        {
            plan = Reverse(plan, second.Route);
        }

        PipeRoute a = plan.FindRoute(first.Route)!;
        PipeRoute b = plan.FindRoute(second.Route)!;

        // In one line the last and the first section become one.
        bool straight = (a.Direction(a.SectionCount - 1) - b.Direction(0)).Length < 1e-6;
        int shift = straight ? a.SectionCount - 1 : a.SectionCount;
        PipeRoute joined = a with
        {
            End = b.End,
            Points = [.. a.Points.SkipLast(straight ? 1 : 0), .. b.Points.Skip(1)],
            Parts = [.. a.Parts, .. b.Parts.Select(p => p with { Section = p.Section + shift })],
            Bevels = a.Bevels is null && b.Bevels is null ? null : [.. a.Bevels ?? [], .. (b.Bevels ?? []).Select(v => v with { Corner = v.Corner + shift })],
            Hose = a.Hose is { } hose ? hose with { ClampEnd = b.Hose?.ClampEnd == true } : null
        };
        plan = PlanEditor.Replace(plan with { Routes = [.. plan.Routes.Where(r => r.Id != b.Id)] }, joined);
        plan = WithBranches(plan, b.Id, e => e with { Route = a.Id, Section = e.Section + shift });
        return PlanEditor.HostsFirst(plan) is null ? throw new PlanException(L.T("A pipe run cannot lead back into itself.")) : plan;
    }

    /// <summary>
    /// Divides a run. What lies between both cuts disappears; without a cut nothing is left on that side.
    /// </summary>
    /// <param name="tee">The tee that stays in the host of a branch when nothing is left on that side.</param>
    /// <returns>The plan and the ids of the runs before and after the gap. The first one that is left keeps the id.</returns>
    public static (RoomPlan Plan, int? Before, int? After) Split(RoomPlan plan, int id, RouteCut? before, RouteCut? after, string tee)
    {
        PipeRoute route = plan.FindRoute(id)!;
        if (before is null)
        {
            plan = LeaveTee(plan, route.Start, tee);
        }

        if (after is null)
        {
            plan = LeaveTee(plan, route.End, tee);
        }

        // The run itself does not change by the tees, because it never branches off from itself.
        int? beforeId = before is null ? null : id;
        int? afterId = after is null ? null : before is null ? id : PlanEditor.NextId(plan);
        List<PipeRoute> rest = [];
        if (before is not null)
        {
            rest.Add(route with
            {
                End = new OpenEnd(before.Point, -route.Direction(before.Section), before.Kind),
                Points = [.. route.Points.Take(before.Section + 1), before.Point],
                Parts = [.. route.Parts.Where(p => IsBefore(p.Section, p.Coordinate))],
                Bevels = Some(route.Bevels?.Where(b => b.Corner <= before.Section)),
                Hose = route.Hose is { } hose ? hose with { ClampEnd = false } : null
            });
        }

        if (after is not null)
        {
            rest.Add(route with
            {
                Id = afterId!.Value,
                Name = before is null ? route.Name : L.F($"Pipe run {afterId}"),
                Start = new OpenEnd(after.Point, route.Direction(after.Section), after.Kind),
                Points = [after.Point, .. route.Points.Skip(after.Section + 1)],
                Parts = [.. route.Parts.Where(p => IsAfter(p.Section, p.Coordinate)).Select(p => p with { Section = p.Section - after.Section })],
                Bevels = Some(route.Bevels?.Where(b => b.Corner > after.Section).Select(b => b with { Corner = b.Corner - after.Section })),
                Hose = route.Hose is { } hose ? hose with { ClampStart = false } : null
            });
        }

        plan = plan with { Routes = [.. plan.Routes.SelectMany(r => r.Id == id ? rest : [r])] };
        plan = WithBranches(plan, id, b => IsBefore(b.Section, b.Coordinate) || after is null || !IsAfter(b.Section, b.Coordinate) ? b : b with { Route = afterId!.Value, Section = b.Section - after.Section });
        return (plan, beforeId, afterId);

        bool IsBefore(int section, double coordinate) => before is not null
            && (section < before.Section || (section == before.Section && (before.Point - route.PointAt(section, coordinate)).Dot(route.Direction(section)) > -0.01));

        bool IsAfter(int section, double coordinate) => after is not null
            && (section > after.Section || (section == after.Section && (route.PointAt(section, coordinate) - after.Point).Dot(route.Direction(section)) > -0.01));

        static Bevel[]? Some(IEnumerable<Bevel>? bevels) => bevels?.ToArray() is { Length: > 0 } some ? some : null;
    }

    /// <summary>The tee of a branch that is taken off stays in its host with an open branch.</summary>
    private static RoomPlan LeaveTee(RoomPlan plan, RouteEnd end, string tee)
    {
        if (end is not BranchEnd branch || plan.FindRoute(branch.Route) is not { } host)
        {
            return plan;
        }

        InlinePart part = new InlinePart(tee, branch.Section, branch.Coordinate).Towards(host.Direction(branch.Section), branch.Direction);
        return PlanEditor.Replace(plan, host with { Parts = [.. host.Parts, part] });
    }

    /// <summary>Moves everything behind a place of a run, together with its open end.</summary>
    /// <param name="along">Distance of the place from the start of the section; infinite for its end or, negative, for its start.</param>
    public static RoomPlan Shift(RoomPlan plan, PipeRoute route, int section, double along, Vec3 by)
    {
        bool all = double.IsNegativeInfinity(along);
        PipeRoute moved = route with
        {
            Points = [.. route.Points.Select((p, i) => i > section || (all && i == section) ? p + by : p)],
            Parts = [.. route.Parts.Select(p => IsBehind(p.Section, p.Coordinate) ? p with { Coordinate = p.Coordinate + by[route.Axis(p.Section)] } : p)]
        };
        moved = moved with
        {
            Start = moved.Start is OpenEnd a ? a with { Point = moved.Points[0] } : moved.Start,
            End = moved.End is OpenEnd b ? b with { Point = moved.Points[^1] } : moved.End
        };
        return WithBranches(PlanEditor.Replace(plan, moved), route.Id, b => IsBehind(b.Section, b.Coordinate) ? b with { Coordinate = b.Coordinate + by[route.Axis(b.Section)] } : b);

        bool IsBehind(int s, double coordinate) =>
            s > section || (s == section && (route.PointAt(s, coordinate) - route.Points[s]).Dot(route.Direction(s)) > along);
    }

    /// <summary>Turns a run like the change from one direction to another one, and moves one of its points to another place.</summary>
    public static RoomPlan Turn(RoomPlan plan, PipeRoute route, Vec3 from, Vec3 to, Vec3 point, Vec3 place) =>
        (from - to).Length < 1e-9 && (point - place).Length < 1e-6 ? plan : Turn(plan, route, 0, Rotation.Between(from, to), point, place);

    /// <summary>Turns a run from one of its sections on, and moves a point of it to another place.</summary>
    /// <param name="first">The first section that turns; the corner before it has to keep its place.</param>
    public static RoomPlan Turn(RoomPlan plan, PipeRoute route, int first, Rotation rotation, Vec3 point, Vec3 place)
    {
        Vec3[] points = [.. route.Points.Select((p, i) => i > first || first == 0 ? Moved(p) : p)];
        for (int i = Math.Max(1, first); i < points.Length; i++)
        {
            // A section that is parallel to an axis stays exactly parallel.
            for (int axis = 0; axis < 3; axis++)
            {
                points[i] = Math.Abs(points[i][axis] - points[i - 1][axis]) < 1e-7 ? points[i].With(axis, points[i - 1][axis]) : points[i];
            }
        }

        PipeRoute turned = route with
        {
            Start = first == 0 && route.Start is OpenEnd a ? a with { Point = points[0], Direction = Turned(a.Direction) } : route.Start,
            End = route.End is OpenEnd b ? b with { Point = points[^1], Direction = Turned(b.Direction) } : route.End,
            Points = points
        };
        turned = turned with
        {
            Parts = [.. route.Parts.Select(p => p.Section < first ? p
                : (p with { Coordinate = Coordinate(p.Section, p.Coordinate) }).Towards(turned.Direction(p.Section), Turned(p.UpIn(route))))]
        };
        return WithBranches(PlanEditor.Replace(plan, turned), route.Id, b => b.Section < first ? b
            : b with { Coordinate = Coordinate(b.Section, b.Coordinate), Direction = Turned(b.Direction) });

        double Coordinate(int section, double coordinate) => Moved(route.PointAt(section, coordinate))[turned.Axis(section)];

        Vec3 Moved(Vec3 p) => rotation.Apply(p - point) + place;

        Vec3 Turned(Vec3 v) => rotation.Apply(v).Snapped();
    }

    /// <summary>Changes the ends of other runs that branch off from a run.</summary>
    private static RoomPlan WithBranches(RoomPlan plan, int host, Func<BranchEnd, BranchEnd> change)
    {
        return plan with { Routes = [.. plan.Routes.Select(r => r with { Start = Changed(r.Start), End = Changed(r.End) })] };

        RouteEnd Changed(RouteEnd end) => end is BranchEnd branch && branch.Route == host ? change(branch) : end;
    }
}
