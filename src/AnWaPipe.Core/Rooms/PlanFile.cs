using System.Text.Json;
using System.Text.Json.Serialization;

using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Localization;

namespace AnWaPipe.Core.Rooms;

/// <summary>Reads and writes plans as JSON files.</summary>
public static class PlanFile
{
    public const string Extension = ".anwapipe";
    private const int FormatVersion = 1;

    private static readonly JsonSerializerOptions s_options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = false,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false), new Vec3Converter() }
    };

    public static void Save(RoomPlan plan, string path)
    {
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, Write(plan));
        File.Move(temporary, path, overwrite: true);
    }

    /// <exception cref="PlanException">The file is not a valid plan.</exception>
    public static RoomPlan Load(string path) => Read(File.ReadAllText(path));

    public static string Write(RoomPlan plan) => JsonSerializer.Serialize(new Document(FormatVersion, plan), s_options);

    public static RoomPlan Read(string json)
    {
        Document? document;
        try
        {
            document = JsonSerializer.Deserialize<Document>(json, s_options);
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            throw new PlanException(L.T("The file is not a plan of AnWa-Pipe or is damaged."));
        }

        if (document?.Version > FormatVersion)
        {
            throw new PlanException(L.T("The plan was saved with a newer version of AnWa-Pipe."));
        }

        return document?.Plan is { } plan && IsValid(plan) ? plan : throw new PlanException(L.T("The file is not a plan of AnWa-Pipe or is damaged."));
    }

    /// <summary>Checks what the planning relies on; wrong lengths are reported by the plan itself.</summary>
    private static bool IsValid(RoomPlan plan)
    {
        if (plan.Name is null || plan.Room?.Openings is null || plan.Devices is null || plan.Routes is null
            || !IsSize(plan.Room.Length) || !IsSize(plan.Room.Width) || !IsSize(plan.Room.Height)
            || plan.Room.Openings.Any(o => o is null || !Enum.IsDefined(o.Wall))
            || plan.Devices.Any(d => d?.Name is null || d.Ports is null || !IsSize(d.Size.X) || !IsSize(d.Size.Y) || !IsSize(d.Size.Z)
                || (d.Head is { } head && (!IsSize(head.Diameter) || !IsSize(head.Height) || head.Height >= d.Size.Z))
                || d.Ports.Any(p => p?.Name is null || !IsAxis(p.Direction) || p.SocketDepth is < 0 or > 1000))
            || plan.Devices.DistinctBy(d => d.Id).Count() != plan.Devices.Count
            || plan.Routes.Any(r => r is null) || plan.Routes.DistinctBy(r => r.Id).Count() != plan.Routes.Count)
        {
            return false;
        }

        return plan.Routes.All(r => r.Name is not null && r.Points?.Count >= 2 && r.Parts is not null && r.Parts.All(p => p?.PartId is not null)
            && IsEnd(r, r.Start) && IsEnd(r, r.End));

        // A run only branches off from an older one, so there are no circles.
        bool IsEnd(PipeRoute route, RouteEnd? end) =>
            end is not null && plan.Locate(end) is not null
            && (end is not BranchEnd branch || (branch.Route < route.Id && IsAxis(branch.Direction)
                && plan.FindRoute(branch.Route)!.Axis(branch.Section) != branch.Direction.MainAxis()));
    }

    private static bool IsSize(double value) => value is > 0 and <= 100_000;

    private static bool IsAxis(Vec3 direction) => direction == Vec3.Along(direction.MainAxis(), direction[direction.MainAxis()]);

    private sealed record Document(int Version, RoomPlan? Plan);

    /// <summary>Points and directions as [x, y, z].</summary>
    private sealed class Vec3Converter : JsonConverter<Vec3>
    {
        public override Vec3 Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            double[]? values = JsonSerializer.Deserialize<double[]>(ref reader, options);
            return values is { Length: 3 } ? new Vec3(values[0], values[1], values[2]) : throw new JsonException("A vector needs three numbers.");
        }

        public override void Write(Utf8JsonWriter writer, Vec3 value, JsonSerializerOptions options)
        {
            writer.WriteStartArray();
            writer.WriteNumberValue(value.X);
            writer.WriteNumberValue(value.Y);
            writer.WriteNumberValue(value.Z);
            writer.WriteEndArray();
        }
    }
}
