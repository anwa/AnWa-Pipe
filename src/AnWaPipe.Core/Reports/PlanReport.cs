using AnWaPipe.Core.Checks;
using AnWaPipe.Core.Flow;
using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Localization;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Purchasing;
using AnWaPipe.Core.Rooms;

namespace AnWaPipe.Core.Reports;

/// <summary>Turns the cutting and purchasing of a plan into tables.</summary>
public static class PlanReport
{
    private static readonly string[] s_axes = ["X", "Y", "Z"];

    public static Report Create(RoomPlan plan, PlanModel model, PurchasePlan purchase, PlanCheck check) =>
        new(plan.Name, Notes(plan, model, purchase),
        [
            Shopping(purchase), Cuts(plan, model, purchase), StockPipes(purchase), Deviations(plan, purchase),
            .. Slanted(plan) is { Rows.Count: > 0 } slanted ? new[] { slanted } : [], Flow(plan, model, check), Checks(plan, model, check),
            .. purchase.Waiting.Count > 0 ? new[] { Waiting(purchase) } : []
        ]);

    private static List<string> Notes(RoomPlan plan, PlanModel model, PurchasePlan purchase)
    {
        List<string> notes = [];
        if (model.Problems.Any(p => p.IsError))
        {
            notes.Add(L.T("The plan has errors, so the lists are not complete. Solve the problems in the planning first."));
        }

        int unconfirmed = model.Pipes.Count(p => !p.IsConfirmed);
        if (unconfirmed > 0)
        {
            notes.Add(L.F($"{unconfirmed} of {model.Pipes.Count} lengths depend on dimensions that are not confirmed. Measure the parts before you cut these pipes."));
        }

        if (purchase.Pieces.Any(p => p.IsCutToFit))
        {
            notes.Add(L.T("Cut the pieces to measure on site last, after the rest of the pipe run is in place."));
        }

        if (!purchase.Cutting.IsProven)
        {
            notes.Add(L.T("The distribution over the pipes is good, but the search was stopped before all possibilities were checked."));
        }

        foreach (PurchaseRow row in purchase.Rows.DistinctBy(r => (r.Supplier, r.PriceDate)))
        {
            notes.Add(L.F($"Gross prices of {row.Supplier}, {row.PriceDate.ToString("d", L.Culture)}, without shipping"));
        }

        if (plan.Prices is not null)
        {
            notes.Add(L.T("The prices are fixed in this plan. Newer prices of the library do not change it."));
        }

        return notes;
    }

    private static ReportTable Shopping(PurchasePlan purchase) => new(
        L.T("Shopping list"),
        [
            new(L.T("Quantity"), ColumnKind.Integer, 6),
            new(L.T("Part"), ColumnKind.Text, 26),
            new(L.T("Article number"), ColumnKind.Text, 15),
            new(L.T("Supplier"), ColumnKind.Text, 10),
            new(L.T("Price"), ColumnKind.Money, 8),
            new(L.T("Total"), ColumnKind.Money, 9),
            new(L.T("Link"), ColumnKind.Link, 32)
        ],
        [
            .. purchase.Rows.OrderBy(r => r.Supplier, StringComparer.CurrentCulture).Select(r => new ReportRow(
                [r.Quantity, r.Name, r.Article.Number, r.Supplier, r.Article.Price, r.Total, r.Url]))
        ],
        [null, L.T("Total"), null, null, null, purchase.Total, null]);

    private static ReportTable Waiting(PurchasePlan purchase) => new(
        L.T("Not installed yet"),
        [
            new(L.T("Quantity"), ColumnKind.Integer, 8),
            new(L.T("Part"), ColumnKind.Text, 40),
            new(L.T("Article number"), ColumnKind.Text, 20),
            new(L.T("Price"), ColumnKind.Money, 10),
            new(L.T("Note"), ColumnKind.Text, 28)
        ],
        [
            .. purchase.Waiting.Select(w => new ReportRow(
                [w.Quantity, w.Name, w.Number, w.Price, w.Price is null ? L.T("price not known, not counted") : L.T("included in the shopping list")]))
        ]);

    private static ReportTable Cuts(RoomPlan plan, PlanModel model, PurchasePlan purchase) => new(
        L.T("Cutting list"),
        [
            new(L.T("No."), ColumnKind.Integer, 5),
            new(L.T("Length in mm"), ColumnKind.Length, 9),
            new(L.T("From pipe"), ColumnKind.Integer, 7),
            new(L.T("Pipe run"), ColumnKind.Text, 13),
            new(L.T("Section"), ColumnKind.Integer, 8),
            new(L.T("From"), ColumnKind.Text, 19),
            new(L.T("To"), ColumnKind.Text, 19),
            new(L.T("Note"), ColumnKind.Text, 26)
        ],
        [
            .. purchase.Pieces.Select(piece =>
            {
                PlannedPipe pipe = model.Pipes[piece.Pipe];
                PipeRoute route = plan.FindRoute(pipe.Route)!;
                List<string> notes = [];
                if (pipe.Pipe.IsHose)
                {
                    notes.Add(L.T("flexible hose"));
                }

                if (piece.IsCutToFit)
                {
                    notes.Add(L.F($"measure on site, {Math.Floor(piece.Length - piece.Range)} to {Math.Ceiling(piece.Length + piece.Range)} mm"));
                }

                if (!pipe.IsConfirmed)
                {
                    notes.Add(L.T("not confirmed"));
                }

                return new ReportRow(
                    [
                        piece.Number, Rounded(piece.Length), piece.StockPipe, route.Name, pipe.Section + 1,
                        End(plan, model, pipe.Pipe.StartFitting, route.Start), End(plan, model, pipe.Pipe.EndFitting, route.End),
                        string.Join("; ", notes)
                    ],
                    piece.Pipe,
                    !pipe.IsConfirmed);
            })
        ]);

    private static ReportTable StockPipes(PurchasePlan purchase) => new(
        L.T("Pipe distribution"),
        [
            new(L.T("Pipe"), ColumnKind.Integer, 6),
            new(L.T("Article number"), ColumnKind.Text, 17),
            new(L.T("Length in mm"), ColumnKind.Length, 10),
            new(L.T("Pieces (number: length)"), ColumnKind.Text, 55),
            new(L.T("Rest in mm"), ColumnKind.Length, 10)
        ],
        [
            .. purchase.Cutting.Pipes.Select((pipe, i) => new ReportRow(
                [
                    i + 1, pipe.Article.Number, pipe.Article.LengthMm,
                    pipe.Pieces.Count == 0 ? L.T("only for the minimum order") : string.Join("  |  ", pipe.Pieces.Select(p => Piece(purchase.Pieces[p]))),
                    Math.Floor(pipe.Rest)
                ]))
        ]);

    private static ReportTable Deviations(RoomPlan plan, PurchasePlan purchase) => new(
        L.T("Deviations"),
        [
            new(L.T("Pipe run"), ColumnKind.Text, 24),
            new(L.T("Direction"), ColumnKind.Text, 10),
            new(L.T("Pieces"), ColumnKind.Text, 24),
            new(L.T("Expected ± mm"), ColumnKind.Length, 14),
            new(L.T("At most ± mm"), ColumnKind.Length, 14),
            new(L.T("Measure on site"), ColumnKind.Text, 14)
        ],
        [
            .. purchase.Chains.Select(chain => new ReportRow(
                [
                    plan.FindRoute(chain.Route)!.Name, s_axes[chain.Axis], string.Join(", ", chain.Pipes.Select(p => p + 1)),
                    Rounded(chain.Typical), Rounded(chain.Worst), chain.FitPipe is int fit ? L.F($"No. {fit + 1}") : string.Empty
                ],
                chain.FitPipe))
        ]);

    /// <summary>What is needed to build the slanted pipes: how far they lead in every direction, and how the elbow before them is turned.</summary>
    private static ReportTable Slanted(RoomPlan plan) => new(
        L.T("Slanted pipes"),
        [
            new(L.T("Pipe run"), ColumnKind.Text, 20),
            new(L.T("Section"), ColumnKind.Integer, 8),
            new(L.T("X in mm"), ColumnKind.Length, 11),
            new(L.T("Y in mm"), ColumnKind.Length, 11),
            new(L.T("Z in mm"), ColumnKind.Length, 11),
            new(L.T("Between the corners in mm"), ColumnKind.Length, 14),
            new(L.T("Slope in °"), ColumnKind.Length, 9),
            new(L.T("Elbow turned to °"), ColumnKind.Length, 13)
        ],
        [
            .. plan.Routes.Where(r => r.Hose is null).SelectMany(route => Enumerable.Range(0, route.SectionCount).Where(route.IsSlanted).Select(section =>
            {
                Vec3 way = route.Points[section + 1] - route.Points[section];
                Vec3 direction = route.Direction(section);
                double? turned = section == 0 ? null : Rounded(InlinePart.AngleOf(route.Direction(section - 1), direction.Across(route.Direction(section - 1)).Normalized()));
                return new ReportRow([route.Name, section + 1, Rounded(way.X), Rounded(way.Y), Rounded(way.Z), Rounded(way.Length), Rounded(double.RadiansToDegrees(Math.Asin(Math.Abs(direction.Z)))), turned]);
            }))
        ]);

    private static ReportTable Flow(RoomPlan plan, PlanModel model, PlanCheck check) => new(
        L.T("Water flow"),
        [
            new(L.T("Pipe run"), ColumnKind.Text, 24),
            new(L.T("Sections"), ColumnKind.Text, 10),
            new(L.T("Side"), ColumnKind.Text, 14),
            new(L.T("Flow in m³/h"), ColumnKind.Number, 13),
            new(L.T("Velocity in m/s"), ColumnKind.Number, 13),
            new(L.T("Loss of head in m"), ColumnKind.Number, 15)
        ],
        [
            .. check.Flow.Pumps.Count == 0 ? [] : check.Flow.Runs.Select(run => new ReportRow(
                [
                    plan.FindRoute(run.Route)!.Name, Sections(run), run.IsSuction ? L.T("Suction side") : L.T("Pressure side"),
                    Math.Abs(run.Flow), run.Velocity, run.Loss
                ],
                PipeOf(model, run.Route, run.FirstSection)))
        ]);

    /// <summary>The sections of a stretch as the user counts them.</summary>
    public static string Sections(RunFlow run) =>
        run.FirstSection == run.LastSection ? $"{run.FirstSection + 1}" : $"{run.FirstSection + 1}–{run.LastSection + 1}";

    private static ReportTable Checks(RoomPlan plan, PlanModel model, PlanCheck check) => new(
        L.T("Checks"),
        [
            new(L.T("Type"), ColumnKind.Text, 10),
            new(L.T("Place"), ColumnKind.Text, 20),
            new(L.T("Result"), ColumnKind.Text, 70)
        ],
        [
            .. model.Problems.Concat(check.Problems).OrderByDescending(p => p.IsError).Select(p => new ReportRow(
                [
                    p.IsError ? L.T("Error") : L.T("Hint"),
                    p.Device is int device ? plan.FindDevice(device)!.Name : p.Route is int route ? plan.FindRoute(route)!.Name : string.Empty,
                    p.Message
                ],
                p.Route is int id ? PipeOf(model, id, p.Section ?? 0) : null,
                p.IsError)),
            .. check.Flow.Pumps.Select(p => new ReportRow(
                [
                    L.T("Information"), plan.FindDevice(p.Device)!.Name,
                    L.F($"The pump delivers {p.Flow.ToString("0.0", L.Culture)} m³/h at a head of {p.Head.ToString("0.0", L.Culture)} m.")
                ])),
            .. check.Notes.Select(n => new ReportRow([L.T("Information"), string.Empty, n]))
        ]);

    private static int? PipeOf(PlanModel model, int route, int section)
    {
        int index = model.Pipes.ToList().FindIndex(p => p.Route == route && p.Section == section);
        return index < 0 ? null : index;
    }

    private static double Rounded(double length) => Math.Round(length, 1, MidpointRounding.AwayFromZero);

    /// <summary>The number and the length to mark on the stock pipe; a piece to measure on site gets its longest length.</summary>
    private static string Piece(CutPiece piece) => piece.IsCutToFit
        ? L.F($"{piece.Number}: up to {Math.Ceiling(piece.StockLength)}")
        : $"{piece.Number}: {Rounded(piece.Length).ToString("0.#", L.Culture)}";

    private static string End(RoomPlan plan, PlanModel model, int fitting, RouteEnd end) =>
        fitting >= 0 ? model.Fittings[fitting].Fitting.Fitting.Name
            : end is PortEnd port && plan.FindDevice(port.Device) is { } device ? $"{device.Name}, {device.Ports[port.Port].Name}" : end is OpenEnd ? L.T("open end") : string.Empty;
}
