using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Parts;

namespace AnWaPipe.Core.SolidCraft;

/// <summary>Turns the model of a part into SolidCraft commands.</summary>
public static class PartModel
{
    public static IReadOnlyList<SolidCraftCommand> Create(Part part) => [.. part.Model.Select(Command)];

    /// <summary>A pipe from the origin along the X axis.</summary>
    public static IReadOnlyList<SolidCraftCommand> Create(Part pipe, double length)
    {
        double outside = pipe["pipeDiameter"];
        double inside = outside - (2 * pipe["wallThickness"]);
        return
        [
            Command(new Round(false, Vec3.Zero, Vec3.UnitX, length, outside, outside), 0),
            Command(new Round(true, Vec3.Zero, Vec3.UnitX, length, inside, inside), 1)
        ];
    }

    /// <summary>Identifies a model, so that a mesh made from an older version is recognized.</summary>
    public static string Fingerprint(IReadOnlyList<SolidCraftCommand> model) =>
        "AnWa-Pipe " + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(SolidCraftCommand.ToScript(model))))[..32];

    internal static JsonArray Array(Vec3 vector) => [vector.X, vector.Y, vector.Z];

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
