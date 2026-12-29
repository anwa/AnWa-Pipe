using System.Text.Json.Serialization;

using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Localization;
using AnWaPipe.Core.Parts;

namespace AnWaPipe.Core.Rooms;

/// <summary>Where a dimension or a property of a device comes from.</summary>
/// <param name="What">What it is about, for example "Length, width, height".</param>
/// <param name="Where">Document, page or way of measuring, or null when nothing more is known.</param>
public sealed record SourceNote(string What, DimensionSource Source, string? Where = null)
{
    [JsonIgnore]
    public bool IsConfirmed => new Dimension(1, Source).IsConfirmed;
}

/// <summary>A device of the library. Placing it copies it into the plan, so a plan never depends on the library of its author.</summary>
/// <param name="IsConfirmed">True when all dimensions that the planning uses come from a data sheet or a measurement.</param>
/// <param name="Elevation">Usual height of the lower face above the floor.</param>
public sealed record DeviceEntry(
    string Id,
    LocalText Name,
    DeviceShape Shape,
    Vec3 Size,
    IReadOnlyList<Port> Ports,
    bool IsConfirmed = false,
    double Elevation = 0,
    DeviceHead? Head = null,
    Mount? Mount = null,
    DeviceHydraulics? Hydraulics = null,
    ServiceSpace? Space = null,
    IReadOnlyList<DeviceBody>? Bodies = null,
    DeviceArticle? Article = null,
    IReadOnlyList<SourceNote>? Sources = null)
{
    /// <summary>Tolerance for rounded values of a data sheet.</summary>
    private const double Tolerance = 1;

    /// <summary>A device of a plan as an entry of the library.</summary>
    public static DeviceEntry From(Device device, string id, LocalText name, IReadOnlyList<SourceNote>? sources = null) => new(
        id, name, device.Shape, device.Size, device.Ports, !device.IsPlaceholder, device.Mount is null ? Math.Round(device.Bounds.Min.Z, 3) : 0, device.Head,
        device.Mount is { } mount ? mount with { Angle = 0 } : null, device.Hydraulics, device.Space, device.Bodies, device.Article, sources);

    /// <summary>The device as it is placed in a plan.</summary>
    public Device ToDevice() => new(
        0, Name.ToString(), Shape, Size, new Vec3(0, 0, Elevation), 0, Ports, !IsConfirmed, Head, Mount, Hydraulics, Space, Bodies, Article);

    /// <summary>Checks what the planning relies on.</summary>
    /// <exception cref="PartDataException">The device is not valid; the message is an English text of the application.</exception>
    public void Check()
    {
        if (string.IsNullOrWhiteSpace(Id) || string.IsNullOrWhiteSpace(Name.De) || string.IsNullOrWhiteSpace(Name.En))
        {
            throw new PartDataException("The id or a name is empty.");
        }

        if (!PlanFile.IsLink(Article?.Url))
        {
            throw new PartDataException("The link is not a valid https address.");
        }

        Device device = ToDevice();
        if (!PlanFile.IsDevice(device) || Math.Abs(Elevation) > 100_000)
        {
            throw new PartDataException("A size, a direction or another value of the device is not valid.");
        }

        if (Shape != DeviceShape.FreeSpace && Ports.Count == 0)
        {
            throw new PartDataException("The device has no connection.");
        }

        if (Article is { } article && (string.IsNullOrWhiteSpace(article.Number) || string.IsNullOrWhiteSpace(article.Supplier)))
        {
            throw new PartDataException("The supplier or the article number of the device is missing.");
        }

        if (IsConfirmed && Sources?.Any(s => !s.IsConfirmed) == true)
        {
            throw new PartDataException("The device is marked as confirmed, but one of its sources is estimated or doubtful.");
        }

        Box3 whole = device.Bounds;
        Vec3 origin = device.Position;
        if (Ports.Any(p => !whole.Contains(Box3.Around(origin + p.Position, origin + p.Position), Tolerance)))
        {
            throw new PartDataException("A connection is outside of the size of the device.");
        }

        if (Bodies is null)
        {
            return;
        }

        if (Head is not null || Shape == DeviceShape.FreeSpace)
        {
            throw new PartDataException("A device with a 3D model has no head and is no free space.");
        }

        IReadOnlyList<Box3> boxes = device.Boxes;
        if (boxes.Any(b => !whole.Contains(b, Tolerance)))
        {
            throw new PartDataException("A body of the 3D model is outside of the size of the device.");
        }

        if (!AreConnected(boxes))
        {
            throw new PartDataException("The bodies of the 3D model do not all touch each other.");
        }

        // The pipe leaves here, so nothing of the device may be in front of the connection.
        if (Ports.Any(p => boxes.Any(b => b.Intersects(Box3.Around(origin + p.Position + (p.Direction * 5), origin + p.Position + (p.Direction * 100), 5), Tolerance))))
        {
            throw new PartDataException("A body of the 3D model is in front of a connection.");
        }
    }

    /// <summary>What is allowed but should be completed or checked by the user.</summary>
    public IReadOnlyList<string> Hints()
    {
        List<string> hints = [];
        Device device = ToDevice();
        if (!IsConfirmed)
        {
            hints.Add(L.T("The dimensions are not confirmed, so the cut lengths at this device are not either."));
        }

        if (Sources is null or { Count: 0 })
        {
            hints.Add(L.T("There is no source for the dimensions."));
        }

        foreach (Port port in Ports.Where(p => p is { Type: PortType.Socket, SocketDepth: null }))
        {
            hints.Add(L.F($"{port.Name}: the depth of the socket is not known; {PlanModel.AssumedSocketDepth} mm are assumed."));
        }

        if (Bodies is not null && Enumerable.Range(0, 3).Any(axis => Math.Abs(device.Boxes.Max(b => b.Max[axis]) - device.Boxes.Min(b => b.Min[axis]) - Size[axis]) > 2))
        {
            hints.Add(L.T("The 3D model does not fill the size of the device."));
        }

        if (device.Function == DeviceFunction.None && Shape != DeviceShape.FreeSpace)
        {
            hints.Add(L.T("The function is missing, so the automatic routing and the flow leave the device out."));
        }
        else if (device.Function == DeviceFunction.Pump && Hydraulics?.Curve is null)
        {
            hints.Add(L.T("The curve of the pump is missing, so the flow cannot be calculated."));
        }
        else if (device.Function is DeviceFunction.Filter or DeviceFunction.UvLamp or DeviceFunction.Cell or DeviceFunction.Heating && Hydraulics?.Kv is null)
        {
            hints.Add(L.T("The Kv value is missing, so its loss of pressure is not counted."));
        }

        if (device.Function is not (DeviceFunction.None or DeviceFunction.Passage or DeviceFunction.Source or DeviceFunction.Return)
            && (!Ports.Any(p => p.Flow == PortFlow.In) || !Ports.Any(p => p.Flow == PortFlow.Out)))
        {
            hints.Add(L.T("The automatic routing needs one connection where water flows in and one where it flows out."));
        }

        return hints;
    }

    /// <summary>The side of the device on which a connection is, before turning.</summary>
    public static string Side(Port port) => port.Direction.MainAxis() switch
    {
        0 => port.Direction.X < 0 ? L.T("at its left end") : L.T("at its right end"),
        1 => port.Direction.Y < 0 ? L.T("at its front") : L.T("at its back"),
        _ => port.Direction.Z < 0 ? L.T("below it") : L.T("above it")
    };

    private static bool AreConnected(IReadOnlyList<Box3> boxes)
    {
        List<Box3> open = [.. boxes.Skip(1)];
        Queue<Box3> reached = new([boxes[0]]);
        while (reached.TryDequeue(out Box3 box))
        {
            foreach (Box3 next in open.Where(b => b.Intersects(box, -0.1)).ToArray())
            {
                open.Remove(next);
                reached.Enqueue(next);
            }
        }

        return open.Count == 0;
    }
}

/// <summary>The devices that can be placed: the shipped ones and those of the user.</summary>
public static class DeviceLibrary
{
    /// <summary>The shipped devices with their sources, in the language of the application.</summary>
    public static IReadOnlyList<DeviceEntry> Shipped()
    {
        IReadOnlyList<Device> pool = PlanTemplates.PoolDevices();

        // The passage of the pool side has two sides; the other one only serves a room without a pool.
        return [.. PlanTemplates.Devices().Where(d => d.Shape != DeviceShape.FreeSpace && d.Name != pool[^1].Name).Concat(pool).Concat(MakerDevices.All())
            .Select(d => DeviceEntry.From(d, $"AnWa-Pipe: {d.Name}", new LocalText(d.Name, d.Name), PlanTemplates.Sources(d.Name)))];
    }

    /// <summary>The shipped devices of certain makers that are not built into the pool, apart from the pump and the filter.</summary>
    public static IReadOnlyList<Device> OfMakers() => MakerDevices.All();

    /// <summary>The devices of the menu for a plan: own ones first, then the shipped ones that fit to it.</summary>
    public static IReadOnlyList<Device> For(RoomPlan plan, IReadOnlyList<DeviceEntry> own)
    {
        IReadOnlyList<Device> pool = PlanTemplates.PoolDevices();
        IReadOnlyList<Device> shipped = PlanTemplates.Devices();
        return
        [
            .. own.Select(d => d.ToDevice()).Where(d => plan.Pool is not null || d.Mount is not { OnPool: true }),
            .. plan.Pool is null ? shipped : pool.Concat(shipped.Where(d => d.Name != pool[^1].Name)),
            .. MakerDevices.All()
        ];
    }
}
