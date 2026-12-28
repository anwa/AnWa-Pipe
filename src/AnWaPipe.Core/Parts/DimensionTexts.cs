using AnWaPipe.Core.Localization;

namespace AnWaPipe.Core.Parts;

/// <summary>English names of the dimensions in the data files; the German names are in the translation table.</summary>
public static class DimensionTexts
{
    public static IReadOnlyDictionary<string, string> Names { get; } = new Dictionary<string, string>
    {
        ["angle"] = "Angle",
        ["pipeDiameter"] = "Pipe diameter",
        ["hoseDiameter"] = "Hose diameter",
        ["wallThickness"] = "Wall thickness",
        ["bendRadius"] = "Smallest bend radius",
        ["outerDiameter"] = "Outside diameter",
        ["spigotDiameter"] = "Spigot diameter",
        ["length"] = "Length",
        ["branchLength"] = "Length of the branch from the axis",
        ["stopDistance"] = "Pipe stop to axis",
        ["socketDepth"] = "Socket depth",
        ["spigotLength"] = "Spigot length",
        ["clampDepth"] = "Insertion depth of the hose",
        ["threadDepth"] = "Thread length",
        ["femaleThreadDepth"] = "Length of the female thread",
        ["threadDiameter"] = "Thread diameter",
        ["bore"] = "Bore",
        ["hexWidth"] = "Width across flats",
        ["collarWidth"] = "Width of the hexagon",
        ["nutDiameter"] = "Nut diameter",
        ["nutWidth"] = "Nut width",
        ["clampDiameter"] = "Clamp diameter",
        ["rimDiameter"] = "Rim diameter",
        ["rimWidth"] = "Rim width",
        ["flangeDiameter"] = "Flange diameter",
        ["flangeWidth"] = "Flange width",
        ["handleWidth"] = "Handle width",
        ["height"] = "Height",
        ["seatHeight"] = "Foot to pipe",
        ["screwHole"] = "Screw hole",
        ["width"] = "Width",
        ["bodyDiameter"] = "Body diameter",
        ["ringDiameter"] = "Ring diameter",
        ["portSpacing"] = "Distance between the ports",
        ["portOffset"] = "Last port to end",
        ["portHeight"] = "Axis to top of the port",
        ["portDiameter"] = "Port diameter"
    };

    public static string Name(string dimension) => L.T(Names[dimension]);

    /// <summary>The value with its unit in the language of the application.</summary>
    public static string Format(string dimension, double value)
    {
        string number = value.ToString("0.##", L.Culture);
        return dimension == "angle" ? $"{number}°" : $"{number} mm";
    }
}
