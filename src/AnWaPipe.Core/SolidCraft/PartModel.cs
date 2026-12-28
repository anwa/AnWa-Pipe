using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Parts;

namespace AnWaPipe.Core.SolidCraft;

/// <summary>Turns the model of a part into SolidCraft commands.</summary>
public static class PartModel
{
    public static IReadOnlyList<SolidCraftCommand> Create(Part part) => Create(part.Model);

    public static IReadOnlyList<SolidCraftCommand> Create(IReadOnlyList<Solid> solids) => [.. solids.SelectMany(Commands)];

    /// <summary>Identifies a model, so that a mesh made from an older version is recognized.</summary>
    public static string Fingerprint(IReadOnlyList<SolidCraftCommand> model) =>
        "AnWa-Pipe " + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(SolidCraftCommand.ToScript(model))))[..32];

    internal static JsonArray Array(Vec3 vector) => [vector.X, vector.Y, vector.Z];

    private static IEnumerable<SolidCraftCommand> Commands(Solid solid, int index)
    {
        if (solid is Bend bend)
        {
            // A circle across the axis is turned around the centre of the bend. The revolution goes to the side of the
            // sketch normal, which is the direction of the axis.
            Vec3 outwards = (bend.Start - bend.Centre).Normalized();
            Vec3 across = bend.Direction.Cross(outwards);
            yield return new SolidCraftCommand("sketch.create", new JsonObject
            {
                ["plane"] = new JsonObject { ["origin"] = Array(bend.Start), ["x_dir"] = Array(outwards), ["y_dir"] = Array(across) }
            });
            yield return new SolidCraftCommand("sketch.circle.center", new JsonObject { ["center"] = new JsonArray(0, 0), ["diameter"] = bend.Diameter });
            yield return new SolidCraftCommand("sketch.finish", []);
        }

        yield return Command(solid, index);
    }

    private static SolidCraftCommand Command(Solid solid, int index)
    {
        (string id, JsonObject parameters) = solid switch
        {
            Round { Diameter: var start, EndDiameter: var end } round when start == end => ("solid.cylinder", Along(round)),
            Round round => ("solid.cone", Cone(round)),
            Ball ball => ("solid.sphere", new JsonObject { ["diameter"] = ball.Diameter, ["center"] = Array(ball.Centre) }),
            Block block => ("solid.box", new JsonObject
            {
                ["length"] = block.Size.X,
                ["width"] = block.Size.Y,
                ["height"] = block.Size.Z,
                ["center"] = Array(block.Centre)
            }),
            Bend bend => ("solid.revolve", new JsonObject
            {
                ["axis"] = new JsonObject { ["origin"] = Array(bend.Centre), ["dir"] = Array(bend.Direction.Cross(bend.Start - bend.Centre).Normalized()) },
                ["angle"] = double.RadiansToDegrees(bend.Angle)
            }),
            _ => throw new ArgumentException($"Unknown body {solid.GetType().Name}.", nameof(solid))
        };
        parameters["name"] = $"{(solid.Cut ? "Cut" : "Body")} {index + 1}";
        parameters["operation"] = solid.Cut ? "cut" : index == 0 ? "new" : "join";
        return new SolidCraftCommand(id, parameters);
    }

    private static JsonObject Along(Round round) => new()
    {
        ["diameter"] = round.Diameter,
        ["height"] = round.Length,
        ["base"] = Array(round.Start),
        ["axis"] = Array(round.Axis)
    };

    private static JsonObject Cone(Round round)
    {
        JsonObject parameters = Along(round);
        parameters["top_diameter"] = round.EndDiameter;
        return parameters;
    }
}
