using System.Text.Json;
using System.Text.Json.Serialization;

using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Localization;

namespace AnWaPipe.Core.Rooms;

/// <summary>Reads and writes plans as JSON files.</summary>
public static class PlanFile
{
    public const string Extension = ".anwapipe";
    private const int FormatVersion = 9;

    /// <summary>More bodies make the automatic routing slow and show nothing that the planning needs.</summary>
    internal const int MostBodies = 60;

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

    public static string Write(RoomPlan plan) => JsonSerializer.Serialize(new Document(NeededVersion(plan), plan), s_options);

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
            || !plan.Devices.All(IsDevice) || plan.Extras?.All(IsExtra) == false
            || !IsSize(plan.Room.WallThickness) || plan.Prices is { IsValid: false }
            || (plan.Pool is { } pool && (!Enum.IsDefined(pool.Shape) || !IsSize(pool.Length) || !IsSize(pool.Width) || !IsSize(pool.Depth) || !IsMargin(pool.SupportX) || !IsMargin(pool.SupportY) || !(pool.WaterBelowRim >= 0 && pool.WaterBelowRim <= pool.Depth) || !Enumerable.Range(0, 3).All(axis => IsNumber(pool.Position[axis]))))
            || plan.Devices.Any(d => d.Mount is { OnPool: true } && plan.Pool is null)
            || plan.Devices.DistinctBy(d => d.Id).Count() != plan.Devices.Count
            || plan.Routes.Any(r => r is null) || plan.Routes.DistinctBy(r => r.Id).Count() != plan.Routes.Count)
        {
            return false;
        }

        return plan.Routes.All(r => r.Name is not null && r.Points?.Count >= 2 && r.Parts is not null && r.Parts.All(p => p?.PartId is not null && IsNumber(p.Angle) && (p.FixedTo is not { } face || Enum.IsDefined(face)))
            && (r.Bevels is null || r.Bevels.All(b => b is not null && b.Corner > 0 && b.Corner < r.SectionCount && IsSize(b.Setback)))
            && (r.Hose is null || IsSize(r.Hose.BendRadius))
            && IsEnd(r, r.Start) && IsEnd(r, r.End)) && PlanEditor.HostsFirst(plan) is not null;

        bool IsEnd(PipeRoute route, RouteEnd? end) =>
            end is not null && plan.Locate(end) is not null
            && (end is not BranchEnd branch || (branch.Route != route.Id && IsDirection(branch.Direction)
                && Math.Abs(plan.FindRoute(branch.Route)!.Direction(branch.Section).Dot(branch.Direction)) < 1e-6))
            && (end is not OpenEnd open || (Enum.IsDefined(open.Kind) && IsDirection(open.Direction)));
    }

    /// <summary>What every device needs, in a plan and in the library.</summary>
    internal static bool IsDevice(Device? d) =>
        d?.Name is not null && d.Ports is not null && Enum.IsDefined(d.Shape) && IsSize(d.Size.X) && IsSize(d.Size.Y) && IsSize(d.Size.Z)
        && (d.Head is not { } head || (IsSize(head.Diameter) && IsSize(head.Height) && head.Height < d.Size.Z))
        && d.Ports.All(p => p?.Name is not null && Enum.IsDefined(p.Type) && IsAxis(p.Direction) && p.SocketDepth is not (< 0 or > 1000))
        && IsHydraulics(d.Hydraulics) && IsSpace(d.Space)
        && (d.Mount is not { } mount || (Enum.IsDefined(mount.Side) && IsNumber(mount.Along) && IsNumber(mount.Offset) && IsNumber(mount.Angle) && (mount.OnPool || mount.Side != MountSide.Floor)))
        && (d.Attitude is not { } attitude || (IsDirection(attitude.X) && IsDirection(attitude.Z) && Math.Abs(attitude.X.Dot(attitude.Z)) < 1e-9))
        && (d.Bodies is null || (d.Bodies.Count is > 0 and <= MostBodies && d.Bodies.All(IsBody)))
        && (d.Article is not { } article || (article.Number is not null && article.Supplier is not null && article.Price is null or (> 0 and < 1_000_000) && IsLink(article.Url)));

    /// <summary>The window opens links on a click, so a plan of someone else must not start anything but a web page.</summary>
    internal static bool IsLink(string? link) => link is null || (Uri.TryCreate(link, UriKind.Absolute, out Uri? url) && url.Scheme == Uri.UriSchemeHttps);

    private static bool IsMargin(double value) => value is >= 0 and <= 10_000;

    private static bool IsBody(DeviceBody? body) =>
        body is not null && Enum.IsDefined(body.Shape) && body.Axis is >= 0 and <= 2
        && Enumerable.Range(0, 3).All(axis => IsNumber(body.Centre[axis]) && IsSize(body.Size[axis]));

    private static bool IsExtra(ExtraItem? item) =>
        item is { Quantity: > 0 and <= PlanExtras.MostPieces } && (item.PartId is null) != (item.Device is null) && (item.Device is null || IsDevice(item.Device));

    /// <summary>
    /// Older versions of AnWa-Pipe refuse a plan of which they would lose something: with 9 devices that are turned freely, with 8 the supports and the water
    /// level of its pool, with 7 its slanted pipes, turned
    /// fittings and clips at a wall, with 6 its open ends and the
    /// branches from a newer pipe run, with 5 its parts without a place, 3D models and
    /// articles of devices and further types of connections, with 4 its fixed prices, with 3 the functions of the
    /// devices and closed valves, with 2 the pool, hoses and 45° elbows.
    /// </summary>
    private static int NeededVersion(RoomPlan plan)
    {
        if (plan.Devices.Any(d => d.Attitude is not null || d.Mount is { Angle: not 0 }))
        {
            return FormatVersion;
        }

        if (plan.Pool is { } pool && (pool.HasSupports || pool.WaterBelowRim != Pool.UsualWaterBelowRim))
        {
            return 8;
        }

        if (plan.Routes.Any(r => Enumerable.Range(0, r.SectionCount).Any(r.IsSlanted) || r.Parts.Any(p => p.Angle != 0 || p.FixedTo is not null)
            || new[] { r.Start, r.End }.Any(e => (e is BranchEnd b && !IsAxis(b.Direction)) || (e is OpenEnd o && !IsAxis(o.Direction)))))
        {
            return 7;
        }

        if (plan.Routes.Any(r => r.HasOpenEnd || new[] { r.Start, r.End }.OfType<BranchEnd>().Any(b => b.Route > r.Id)))
        {
            return 6;
        }

        if (plan.Extras is not null || plan.Devices.Any(d => d.Bodies is not null || d.Article is not null || d.Ports.Any(p => p.Type > PortType.Thread2)))
        {
            return 5;
        }

        if (plan.Prices is not null)
        {
            return 4;
        }

        if (plan.Devices.Any(d => d.Hydraulics is not null || d.Space is not null || d.Ports.Any(p => p.Flow != PortFlow.None || p.HasUnion))
            || plan.Routes.Any(r => r.Parts.Any(p => p.IsClosed)))
        {
            return 3;
        }

        return plan.Pool is not null || plan.Devices.Any(d => d.Mount is not null) || plan.Routes.Any(r => r.Hose is not null || r.Bevels is not null) ? 2 : 1;
    }

    private static bool IsHydraulics(DeviceHydraulics? hydraulics) => hydraulics is null
        || ((hydraulics.Curve is null || IsCurve(hydraulics.Curve))
            && new[] { hydraulics.Kv, hydraulics.LeastFlow, hydraulics.MostFlow }.All(v => v is null or (> 0 and <= 10_000)));

    /// <summary>True for at least two points that begin at no flow, with rising flow and falling head.</summary>
    public static bool IsCurve(IReadOnlyList<CurvePoint> curve) =>
        curve.Count >= 2 && curve.All(p => p is { Flow: >= 0 and <= 10_000, Head: >= 0 and <= 1_000 }) && curve[0].Flow == 0
        && Enumerable.Range(1, curve.Count - 1).All(i => curve[i].Flow > curve[i - 1].Flow && curve[i].Head < curve[i - 1].Head);

    private static bool IsSpace(ServiceSpace? space) =>
        space is null || new[] { space.Left, space.Right, space.Front, space.Back, space.Above, space.Below }.All(v => v is >= 0 and <= 100_000);

    private static bool IsNumber(double value) => Math.Abs(value) <= 100_000;

    private static bool IsSize(double value) => value is > 0 and <= 100_000;

    /// <summary>True for a direction of length 1 along an axis.</summary>
    private static bool IsAxis(Vec3 direction) => direction == Vec3.Along(direction.MainAxis(), direction[direction.MainAxis()]);

    private static bool IsDirection(Vec3 direction) => Math.Abs(direction.Length - 1) < 1e-6;

    private sealed record Document(int Version, RoomPlan? Plan);

    /// <summary>Points and directions as [x, y, z].</summary>
    internal sealed class Vec3Converter : JsonConverter<Vec3>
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
