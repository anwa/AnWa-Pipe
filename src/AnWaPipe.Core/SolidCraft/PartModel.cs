using System.Text.Json.Nodes;

using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Parts;

namespace AnWaPipe.Core.SolidCraft;

/// <summary>Builds the solid models of the parts from their dimensions.</summary>
public static class PartModel
{
    public static IReadOnlyList<SolidCraftCommand> Create(Fitting fitting)
    {
        var commands = new List<SolidCraftCommand>();

        // Outside first, then the bore, then the sockets, so that every cut goes through the finished outside.
        AddArms("Outside", fitting.OuterDiameter, cut: false);
        AddArms("Bore", fitting.BoreDiameter, cut: true);
        for (int i = 0; i < fitting.Sockets.Count; i++)
        {
            Socket socket = fitting.Sockets[i];
            commands.Add(Cylinder($"Socket {i + 1}", fitting.PipeDiameter, socket.SocketDepth, socket.Direction * socket.StopDistance, socket.Direction, "cut"));
        }

        return commands;

        void AddArms(string name, double diameter, bool cut)
        {
            for (int i = 0; i < fitting.Sockets.Count; i++)
            {
                Socket socket = fitting.Sockets[i];
                string operation = cut ? "cut" : i == 0 ? "new" : "join";
                commands.Add(Cylinder($"{name} {i + 1}", diameter, socket.RimDistance, Vec3.Zero, socket.Direction, operation));
            }

            if (fitting.Kind == FittingKind.Elbow90)
            {
                // Rounds the outer corner where the two arms of an elbow meet.
                commands.Add(new SolidCraftCommand("solid.sphere", new JsonObject
                {
                    ["name"] = $"{name} corner",
                    ["diameter"] = diameter,
                    ["center"] = Array(Vec3.Zero),
                    ["operation"] = cut ? "cut" : "join"
                }));
            }
        }
    }

    /// <summary>A pipe from the origin along the X axis.</summary>
    public static IReadOnlyList<SolidCraftCommand> Create(Pipe pipe, double length) =>
    [
        Cylinder("Outside", pipe.OuterDiameter, length, Vec3.Zero, Vec3.UnitX, "new"),
        Cylinder("Bore", pipe.InnerDiameter, length, Vec3.Zero, Vec3.UnitX, "cut")
    ];

    internal static JsonArray Array(Vec3 vector) => [vector.X, vector.Y, vector.Z];

    private static SolidCraftCommand Cylinder(string name, double diameter, double height, Vec3 start, Vec3 axis, string operation) =>
        new("solid.cylinder", new JsonObject
        {
            ["name"] = name,
            ["diameter"] = diameter,
            ["height"] = height,
            ["base"] = Array(start),
            ["axis"] = Array(axis),
            ["operation"] = operation
        });
}
