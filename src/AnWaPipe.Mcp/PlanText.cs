using System.Globalization;
using System.Text;

using AnWaPipe.Core.Automation;
using AnWaPipe.Core.Checks;
using AnWaPipe.Core.Flow;
using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Planning;
using AnWaPipe.Core.Purchasing;
using AnWaPipe.Core.Reports;
using AnWaPipe.Core.Rooms;

namespace AnWaPipe.Mcp;

/// <summary>Describes plans for a language model: short, with all ids that the other tools need.</summary>
internal static class PlanText
{
    public static string Plan(RoomPlan plan, PlanStore store)
    {
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"Plan \"{plan.Name}\"");
        text.AppendLine(CultureInfo.InvariantCulture, $"Room: length X {N(plan.Room.Length)}, width Y {N(plan.Room.Width)}, height Z {N(plan.Room.Height)} mm, walls {N(plan.Room.WallThickness)} mm");
        foreach (Opening opening in plan.Room.Openings)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"  opening in the {Lower(opening.Wall)} wall: offset {N(opening.Offset)}, width {N(opening.Width)}, sill {N(opening.Sill)}, height {N(opening.Height)}");
        }

        if (plan.Pool is { } pool)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"Pool: {Lower(pool.Shape)}, front left corner at rim height {P(pool.Position)}, length {N(pool.Length)}, width {N(pool.Width)}, depth {N(pool.Depth)}, water {N(pool.WaterBelowRim)} below the rim, {pool.Volume:0.#} m³{(pool.HasSupports ? $", supports stand out {N(pool.SupportX)} left and right, {N(pool.SupportY)} front and back" : string.Empty)}");
        }

        text.AppendLine("Devices:");
        foreach (Device device in plan.Devices)
        {
            string place = device.Mount is { } mount
                ? $"in the {Lower(mount.Side)} {(mount.OnPool ? "side of the pool" : "wall of the room")}, along {N(mount.Along)}, offset {N(mount.Offset)}"
                : device.Attitude is { } attitude
                    ? $"centre {P(device.Middle)}, lowest point at height {N(Math.Round(device.Bounds.Min.Z, 3) + 0.0)}, turned freely: its length points to {Direction(attitude.X)}, its height to {Direction(attitude.Z)}"
                    : $"centre of its lower face {P(device.Position)}, {device.Turns} quarter turns";
            place += device.Mount is { Angle: not 0 } ? $", turned by {N(DeviceTurning.AngleOf(device))}°" : string.Empty;
            text.AppendLine(CultureInfo.InvariantCulture, $"  {device.Id} \"{device.Name}\": {device.Function}, size {P(device.Size)}, {place}{(device.IsPlaceholder ? ", dimensions not confirmed" : string.Empty)}");
            for (int i = 0; i < device.Ports.Count; i++)
            {
                Port port = device.Ports[i];
                string state = PlanEditor.IsConnected(plan, device.Id, i) ? "connected" : "free";
                text.AppendLine(CultureInfo.InvariantCulture, $"    port {i} \"{port.Name}\": {port.Type}{(port.HasUnion ? " with union" : string.Empty)}, flow {Lower(port.Flow)}, at {P(device.PortPoint(i))}, pipe leaves {Direction(device.PortDirection(i))}, {state}");
            }
        }

        text.AppendLine("Pipe runs:");
        foreach (PipeRoute route in plan.Routes)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"  {route.Id} \"{route.Name}\" ({(route.Hose is null ? "pipe" : "hose")}): from {End(plan, route.Start)} to {End(plan, route.End)}");
            for (int i = 0; i < route.SectionCount; i++)
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"    section {i}: {P(route.Points[i])} -> {P(route.Points[i + 1])}, {N(route.Length(i))} mm{(route.IsSlanted(i) ? ", slanted" : string.Empty)}");
            }

            for (int i = 0; i < route.Parts.Count; i++)
            {
                InlinePart part = route.Parts[i];
                text.AppendLine(CultureInfo.InvariantCulture, $"    part {i}: {part.PartId} in section {part.Section} at {"XYZ"[route.Axis(part.Section)]} {N(part.Coordinate)}, turned to {N(InlinePart.AngleOf(route.Direction(part.Section), part.UpIn(route)))}°{(part.FixedTo is { } face ? $", fixed to {Lower(face)}" : string.Empty)}{(part.IsClosed ? ", closed" : string.Empty)}");
            }
        }

        FreeConnection[] free = [.. PlanBuilder.FreeConnections(plan, store.Library)];
        if (free.Length > 0)
        {
            text.AppendLine("Free connections, for attach_part and connect:");
            foreach (FreeConnection connection in free)
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"  \"{Address(connection.Target)}\" at {P(connection.Point)}, next part goes {Direction(connection.Direction)}");
            }
        }

        IReadOnlyList<WaitingRow> waiting = PurchasePlan.Wait(plan, store.Library);
        if (waiting.Count > 0)
        {
            text.AppendLine("Not installed yet, but counted in the shopping list:");
            for (int i = 0; i < waiting.Count; i++)
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"  {waiting[i].Quantity} x {plan.Extras![i].PartId ?? $"device \"{waiting[i].Name}\""}{(waiting[i].Price is null ? ", without a price" : string.Empty)}");
            }
        }

        text.Append(Check(plan, store));
        return text.ToString();
    }

    /// <summary>The figures, the operating point and all problems of a plan.</summary>
    public static string Check(RoomPlan plan, PlanStore store)
    {
        var model = PlanModel.Create(plan, store.Library);
        var check = PlanCheck.Create(plan, model, store.Library, store.Flow);
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"Figures: {Figures(PlanFigures.Create(plan, store.Library, store.Cutting, store.Purchase, store.Flow))}");
        int unconfirmed = model.Pipes.Count(p => !p.IsConfirmed);
        if (unconfirmed > 0)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"{unconfirmed} of {model.Pipes.Count} cut lengths depend on dimensions that are not confirmed. The user has to measure the parts before cutting.");
        }

        IReadOnlyList<PlanProblem> problems = [.. model.Problems.OrderByDescending(p => p.IsError), .. check.Problems];
        text.AppendLine(problems.Count == 0 ? "Problems: none" : "Problems:");
        foreach (PlanProblem problem in problems)
        {
            string place = problem.Device is int device ? $" [device {device}]"
                : problem.Route is int route ? $" [pipe run {route}{(problem.Section is int section ? $", section {section}" : string.Empty)}]" : string.Empty;
            text.AppendLine(CultureInfo.InvariantCulture, $"  {(problem.IsError ? "ERROR" : "hint")}{place}: {problem.Message}");
        }

        foreach (string note in check.Notes)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"  note: {note}");
        }

        return text.ToString();
    }

    public static string Figures(PlanFigures f)
    {
        string flow = f.Flow is { } m3 ? string.Create(CultureInfo.InvariantCulture, $"{m3:0.0} m³/h at a head of {f.Head:0.0} m") : "no flow";
        return string.Create(CultureInfo.InvariantCulture, $"{f.Price:0.00} EUR without shipping, devices only with a known price, {f.Joints} glued joints, {f.PipeLength:0.0} m pipe and hose, {flow}, {f.Errors} errors, {f.Hints} hints");
    }

    public static string Table(ReportTable table)
    {
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"# {table.Title}");
        text.AppendLine(string.Join(" | ", table.Columns.Select(c => c.Title)));
        foreach (IReadOnlyList<object?> cells in table.Rows.Select(r => r.Cells).Concat(table.Total is { } total ? [total] : []))
        {
            text.AppendLine(string.Join(" | ", cells.Select((cell, i) => Report.Text(cell, table.Columns[i].Kind))));
        }

        return text.ToString();
    }

    /// <summary>How the tools name a free connection.</summary>
    public static string Address(PlanTarget target) => target switch
    {
        PortTarget port => string.Create(CultureInfo.InvariantCulture, $"device {port.Device} port {port.Port}"),
        OpenTarget open => string.Create(CultureInfo.InvariantCulture, $"run {open.Route} {(open.AtStart ? "start" : "end")}"),
        TeeTarget tee => string.Create(CultureInfo.InvariantCulture, $"run {tee.Route} part {tee.Part}"),
        _ => string.Empty
    };

    /// <param name="angle">Its angle around the pipe that holds it, or null for a piece without one.</param>
    public static string Piece(int number, PlanPiece piece, double? angle) => string.Create(CultureInfo.InvariantCulture, $"{number}: {piece.Article} {piece.Description}, section {piece.Section}{(piece.InlinePart is int part ? $", part {part}" : string.Empty)}, at {P(piece.Place)}{(angle is double turned ? $", turned to {N(turned)}°" : string.Empty)}");

    private static string End(RoomPlan plan, RouteEnd end) => end switch
    {
        PortEnd port => $"device {port.Device} port {port.Port} (\"{plan.FindDevice(port.Device)!.Name}\")",
        BranchEnd branch => $"a tee in pipe run {branch.Route} section {branch.Section} at {N(branch.Coordinate)}",
        OpenEnd open => open.Kind == OpenEndKind.Cap ? "a cap" : "an open end",
        _ => string.Empty
    };

    internal static string Direction(Vec3 direction) => !PipeRoute.IsAlongAxis(direction)
        ? string.Create(CultureInfo.InvariantCulture, $"({direction.X:0.###}, {direction.Y:0.###}, {direction.Z:0.###})")
        : $"{(direction[direction.MainAxis()] > 0 ? "+" : "-")}{"XYZ"[direction.MainAxis()]}";

    private static string P(Vec3 point) => $"({N(point.X)}, {N(point.Y)}, {N(point.Z)})";

    private static string N(double value) => value.ToString("0.#", CultureInfo.InvariantCulture);

    private static string Lower<T>(T value)
        where T : struct, Enum => value.ToString().ToLowerInvariant();
}
