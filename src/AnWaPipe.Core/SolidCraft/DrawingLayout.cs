using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Planning;

namespace AnWaPipe.Core.SolidCraft;

/// <summary>A part that gets a balloon.</summary>
/// <param name="IsPipe">True for a pipe, false for a fitting.</param>
/// <param name="Index">Index in the pipes or fittings of the assembly.</param>
/// <param name="Edge">Point on an edge of the part in the assembled state.</param>
/// <param name="Circle">Centre of the balloon on paper, from the centre of the view, in millimetres.</param>
public sealed record Balloon(bool IsPipe, int Index, Vec3 Edge, PaperPoint Circle);

/// <summary>Scale and balloon positions of the exploded view on an A3 sheet.</summary>
public sealed record DrawingLayout(int Scale, IReadOnlyList<Balloon> Balloons)
{
    /// <summary>Room for the view beside the parts list and above the title block.</summary>
    public const double ViewWidth = 230;
    public const double ViewHeight = 185;

    private const double LeaderLength = 18;
    private const double PipeOffset = 18;
    private static readonly int[] s_scales = [1, 2, 5, 10, 20, 50, 100];

    public static DrawingLayout Create(PipeAssembly assembly, ExplodedLayout exploded)
    {
        (PaperPoint min, PaperPoint max) = Bounds(assembly, exploded);
        int scale = s_scales.FirstOrDefault(s => (max.X - min.X) / s <= ViewWidth && (max.Y - min.Y) / s <= ViewHeight);
        if (scale == 0)
        {
            throw new InvalidOperationException("The pipe run is too large for one sheet.");
        }

        PaperPoint centre = (min + max) * 0.5;
        var balloons = new List<Balloon>();
        var numbered = new HashSet<(string, string)>();
        for (int i = 0; i < assembly.Pipes.Count; i++)
        {
            PlacedPipe pipe = assembly.Pipes[i];
            if (numbered.Add((pipe.Pipe.ArticleNumber, PartTexts.Describe(pipe.Pipe, pipe.Length))))
            {
                // The balloon stands beside the pipe instead of beside the joint, away from the fitting's balloon.
                PaperPoint along = IsometricView.Project(pipe.Placement.XAxis);
                Add(true, i, pipe.Placement.Origin, pipe.Placement.XAxis, pipe.Pipe.OuterDiameter, exploded.Pipes[i], along * (PipeOffset / along.Length));
            }
        }

        for (int i = 0; i < assembly.Fittings.Count; i++)
        {
            PlacedFitting fitting = assembly.Fittings[i];
            if (numbered.Add((fitting.Fitting.ArticleNumber, PartTexts.Describe(fitting.Fitting))))
            {
                Vec3 axis = fitting.SocketDirection(0);
                Add(false, i, fitting.Placement.Origin + (axis * fitting.Fitting.Sockets[0].RimDistance), axis, fitting.Fitting.OuterDiameter, exploded.Fittings[i], default);
            }
        }

        return new DrawingLayout(scale, balloons);

        void Add(bool isPipe, int index, Vec3 rimCentre, Vec3 axis, double diameter, Vec3 shift, PaperPoint offset)
        {
            // The leader ends where the rim touches the outline of the part.
            PaperPoint beside = IsometricView.Beside(axis);
            Vec3 edge = rimCentre + (IsometricView.Unproject(beside) * (diameter / 2));
            PaperPoint arrow = (IsometricView.Project(edge + shift) - centre) * (1.0 / scale);
            balloons.Add(new Balloon(isPipe, index, edge, arrow + (beside * LeaderLength) + offset));
        }
    }

    private static (PaperPoint Min, PaperPoint Max) Bounds(PipeAssembly assembly, ExplodedLayout exploded)
    {
        var points = new List<PaperPoint>();
        for (int i = 0; i < assembly.Fittings.Count; i++)
        {
            PlacedFitting fitting = assembly.Fittings[i];
            Vec3 origin = fitting.Placement.Origin + exploded.Fittings[i];
            for (int socket = 0; socket < fitting.Fitting.Sockets.Count; socket++)
            {
                Vec3 axis = fitting.SocketDirection(socket);
                AddRim(origin, axis, fitting.Fitting.OuterDiameter);
                AddRim(origin + (axis * fitting.Fitting.Sockets[socket].RimDistance), axis, fitting.Fitting.OuterDiameter);
            }
        }

        // Every pipe lies between two fittings and needs no points of its own.
        return (new PaperPoint(points.Min(p => p.X), points.Min(p => p.Y)), new PaperPoint(points.Max(p => p.X), points.Max(p => p.Y)));

        void AddRim(Vec3 centre, Vec3 axis, double diameter)
        {
            Placement frame = Placement.Along(centre, axis);
            for (int degrees = 0; degrees < 360; degrees += 5)
            {
                (double sin, double cos) = Math.SinCos(double.DegreesToRadians(degrees));
                points.Add(IsometricView.Project(frame.Point(new Vec3(0, cos, sin) * (diameter / 2))));
            }
        }
    }
}
