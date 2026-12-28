using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

using AnWaPipe.Core.Flow;
using AnWaPipe.Core.Reports;
using AnWaPipe.Core.Rooms;
using AnWaPipe.Core.Settings;

using AnWaSoft.Design.Wpf.Controls;
using AnWaSoft.Design.Wpf.Status;

namespace AnWaPipe.Windows;

/// <summary>The point at which the pump works, the flow in every pipe run and the limits for its velocity.</summary>
public sealed class FlowPanel : StackPanel
{
    private PlanSession? _session;
    private bool _outdated;

    public FlowPanel() => IsVisibleChanged += (_, _) =>
    {
        if (IsVisible && _outdated)
        {
            Rebuild();
        }
    };

    private static AppSettings Settings => ((App)Application.Current).Settings;

    public void Start(PlanSession session)
    {
        _session = session;
        session.Changed += Refresh;
        Rebuild();
    }

    public void Stop() => _session!.Changed -= Refresh;

    /// <summary>Draws the curve again, for example in the colours of another theme.</summary>
    public void InvalidateChart()
    {
        foreach (PumpChart chart in Children.OfType<PumpChart>())
        {
            chart.InvalidateVisual();
        }
    }

    public static string Describe(RunFlow run)
    {
        string sections = run.FirstSection == run.LastSection ? L.F($"Section {run.FirstSection + 1}") : L.F($"Sections {PlanReport.Sections(run)}");
        return $"{sections}: {L.F($"{Text(Math.Abs(run.Flow), "0.0")} m³/h, {Text(run.Velocity, "0.00")} m/s, loss {Text(run.Loss, "0.00")} m")}";
    }

    private static string Text(double value, string format) => value.ToString(format, L.Culture);

    /// <summary>The panel is only filled while it can be seen, so that dragging in the plan stays fast.</summary>
    private void Refresh()
    {
        _outdated = true;
        if (IsVisible)
        {
            Rebuild();
        }
    }

    private void Rebuild()
    {
        _outdated = false;
        Children.Clear();
        PlanSession session = _session!;
        PlanFlow flow = session.Check.Flow;
        foreach (PumpPoint point in flow.Pumps)
        {
            Device pump = session.Plan.FindDevice(point.Device)!;
            Add($"{Text(point.Flow, "0.0")} m³/h", "AnWaSoft.Text.Headline", 0);
            Add(L.F($"{pump.Name} at a head of {Text(point.Head, "0.0")} m"), "AnWaSoft.Text.Muted", 0);
            Children.Add(new PumpChart(pump.Hydraulics!.Curve!, point) { Height = 190, Margin = new Thickness(0, 12, 0, 0) });
        }

        if (flow.Pumps.Count == 0)
        {
            Add(L.T("No flow"), "AnWaSoft.Text.Headline", 0);
            Add(L.T("The flow is calculated as soon as a pump with a curve is connected to the pool on both sides: from a skimmer or drain to an inlet."), "AnWaSoft.Text.Muted", 4);
        }

        foreach (string note in session.Check.Notes)
        {
            Add(note, null, 8);
        }

        if (flow.Pumps.Count > 0)
        {
            Add(L.T("Pipe runs"), "AnWaSoft.Text.CardTitle", 20);
            var list = new ListBox { Margin = new Thickness(0, 4, 0, 0) };
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            AutomationProperties.SetName(list, L.T("Pipe runs"));
            foreach (RunFlow run in flow.Runs)
            {
                string text = $"{session.Plan.FindRoute(run.Route)!.Name}{Environment.NewLine}{Describe(run)}";
                double most = run.IsSuction ? session.FlowSettings.MostSuction : session.FlowSettings.MostPressure;
                var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
                if (run.Velocity > most)
                {
                    block.SetResourceReference(TextBlock.ForegroundProperty, "AnWaSoft.Brush.Status.Warning");
                }

                var item = new ListBoxItem { Content = block, Padding = new Thickness(8, 4, 8, 4), Tag = new PlanSelection(Route: run.Route, Section: run.FirstSection) };
                AutomationProperties.SetName(item, text);
                list.Items.Add(item);
            }

            list.SelectionChanged += (_, _) =>
            {
                if (list.SelectedItem is ListBoxItem { Tag: PlanSelection selection })
                {
                    session.Select(selection);
                }
            };
            Children.Add(list);
        }

        Add(L.T("Hint above this velocity"), "AnWaSoft.Text.CardTitle", 20);
        Children.Add(Limit("mostSuction", L.T("Suction side in m/s"), session.FlowSettings.MostSuction, v => session.FlowSettings with { MostSuction = v }));
        Children.Add(Limit("mostPressure", L.T("Pressure side in m/s"), session.FlowSettings.MostPressure, v => session.FlowSettings with { MostPressure = v }));
    }

    private void Add(string text, string? style, double gap)
    {
        var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, gap, 0, 0) };
        if (style is not null)
        {
            block.Style = (Style)FindResource(style);
        }

        Children.Add(block);
    }

    private TextBox Limit(string id, string label, double value, Func<double, FlowSettings> change) => PlanProperties.NumberField(id, label, value, v =>
    {
        FlowSettings settings = change(v);
        try
        {
            ((App)Application.Current).Apply(Settings with { Flow = settings });
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            MessageDialog.Show(Window.GetWindow(this), exception.Message, L.T("The settings could not be saved"), StatusKind.Error, L.T("OK"));
        }

        // The field is replaced when the panel is filled again, so its own event has to end first.
        Dispatcher.BeginInvoke(() => _session!.Use(settings));
    }, 0.1, 10);

    /// <summary>The curve of a pump with the point at which it meets the losses of the plan.</summary>
    private sealed class PumpChart(IReadOnlyList<CurvePoint> curve, PumpPoint point) : FrameworkElement
    {
        protected override void OnRender(DrawingContext drawing)
        {
            const double Left = 34;
            const double Bottom = 34;
            const double Top = 8;
            const double Right = 12;
            double mostFlow = Math.Max(curve[^1].Flow, point.Flow) * 1.05;
            double mostHead = curve[0].Head * 1.1;
            var muted = (Brush)FindResource("AnWaSoft.Brush.TextMuted");
            var grid = new Pen((Brush)FindResource("AnWaSoft.Brush.RowAlternate"), 1);
            double flowStep = Step(mostFlow);
            double headStep = Step(mostHead);
            for (double q = 0; q <= mostFlow; q += flowStep)
            {
                drawing.DrawLine(grid, At(q, 0), At(q, mostHead));
                FormattedText text = Label(q.ToString("0.#", L.Culture));
                drawing.DrawText(text, At(q, 0) + new Vector(-text.Width / 2, 3));
            }

            for (double h = 0; h <= mostHead; h += headStep)
            {
                drawing.DrawLine(grid, At(0, h), At(mostFlow, h));
                FormattedText text = Label(h.ToString("0.#", L.Culture));
                drawing.DrawText(text, At(0, h) + new Vector(-text.Width - 5, -text.Height / 2));
            }

            FormattedText unit = Label("m³/h");
            drawing.DrawText(unit, new Point(ActualWidth - Right - unit.Width, ActualHeight - unit.Height));
            drawing.DrawText(Label("m"), new Point(0, 0));

            // The losses rise with the square of the flow and go through the calculated point.
            double factor = point.Head / (point.Flow * point.Flow);
            double end = Math.Min(mostFlow, Math.Sqrt(mostHead / factor));
            Line([.. Enumerable.Range(0, 41).Select(i => end * i / 40).Select(q => At(q, factor * q * q))], new Pen(muted, 1.5) { DashStyle = DashStyles.Dash });
            Line([.. curve.Select(p => At(p.Flow, p.Head))], new Pen((Brush)FindResource("AnWaSoft.Brush.Primary"), 2.5));
            drawing.DrawEllipse((Brush)FindResource("AnWaSoft.Brush.Accent"), new Pen(Brushes.White, 1.5), At(point.Flow, point.Head), 6, 6);

            Point At(double flow, double head) => new(
                Left + ((ActualWidth - Left - Right) * flow / mostFlow), ActualHeight - Bottom - ((ActualHeight - Bottom - Top) * head / mostHead));

            void Line(Point[] points, Pen pen)
            {
                for (int i = 1; i < points.Length; i++)
                {
                    drawing.DrawLine(pen, points[i - 1], points[i]);
                }
            }

            FormattedText Label(string text) => new(
                text, L.Culture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 11, muted, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        }

        /// <summary>A round distance that gives about five lines.</summary>
        private static double Step(double most)
        {
            double power = Math.Pow(10, Math.Floor(Math.Log10(most / 5)));
            return new[] { 1, 2, 5, 10 }.Select(f => f * power).First(s => most / s <= 7);
        }
    }
}
