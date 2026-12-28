using AnWaPipe.Core.Localization;
using AnWaPipe.Core.Rooms;

namespace AnWaPipe.Core.Parts;

/// <summary>A part or device of a library file before it is taken over.</summary>
/// <param name="Error">Why it cannot be used, or null when it is valid.</param>
/// <param name="Facts">What the program has understood, to compare with the data sheet.</param>
/// <param name="Hints">What should be completed or checked.</param>
public sealed record CheckedItem(string Id, string Name, string? Error, IReadOnlyList<string> Facts, IReadOnlyList<string> Hints);

/// <summary>Checks new parts and devices and tells what the program makes of them.</summary>
public static class LibraryCheck
{
    public static IReadOnlyList<CheckedItem> Create(PartLibrary library, LibraryFile file)
    {
        List<CheckedItem> items = [];
        HashSet<string> ids = new(StringComparer.OrdinalIgnoreCase);
        foreach (PartData data in file.Parts ?? [])
        {
            items.Add(Checked(data.Id, data.Name, ids, () =>
            {
                // A part with the same id is a correction of an own one.
                Part part = PartLibrary.CreateOwn(data, [.. library.Parts.Where(p => !p.IsOwn || p.Id != data.Id)]);
                return (Facts(part), Hints(part));
            }));
        }

        foreach (DeviceEntry device in file.Devices ?? [])
        {
            items.Add(Checked(device.Id, device.Name, ids, () =>
            {
                device.Check();
                return (Facts(device), device.Hints());
            }));
        }

        return items;
    }

    /// <summary>The result as lines of text.</summary>
    public static IEnumerable<string> Lines(CheckedItem item)
    {
        yield return item.Error is null ? L.F($"{item.Name}: can be used") : L.F($"{item.Name}: cannot be used. {item.Error}");
        foreach (string fact in item.Facts)
        {
            yield return $"  {fact}";
        }

        foreach (string hint in item.Hints)
        {
            yield return $"  {L.T("Check")}: {hint}";
        }
    }

    private static CheckedItem Checked(string id, LocalText name, HashSet<string> ids, Func<(IReadOnlyList<string> Facts, IReadOnlyList<string> Hints)> check)
    {
        try
        {
            if (!ids.Add(id))
            {
                throw new PartDataException("The part or one of its article numbers exists twice.");
            }

            (IReadOnlyList<string> facts, IReadOnlyList<string> hints) = check();
            return new CheckedItem(id, name.ToString(), null, facts, hints);
        }
        catch (PartDataException exception)
        {
            return new CheckedItem(id, name.ToString(), L.T(exception.Message), [], []);
        }
    }

    private static List<string> Facts(Part part) =>
    [
        .. PartDetails.Connections(part),
        .. PartDetails.Dimensions(part).Select(d => $"{d.Name}: {d.Value} ({d.SourceText})")
    ];

    private static List<string> Hints(Part part)
    {
        List<string> hints = [];
        if (part.CutLengthIsUnconfirmed)
        {
            hints.Add(L.T("A dimension that decides the cut length is not confirmed. Measure a sample before cutting pipes."));
        }

        return hints;
    }

    private static List<string> Facts(DeviceEntry device) =>
    [
        L.F($"Size {device.Size.X} x {device.Size.Y} x {device.Size.Z} mm (length, width, height)"),
        .. device.Ports.Select(p => L.F($"{p.Name}, {DeviceEntry.Side(p)}: {PortTexts.Describe(p)}, centre at {p.Position.X} / {p.Position.Y} / {p.Position.Z} mm")),
        .. device.Bodies is null ? Array.Empty<string>() : [L.F($"3D model made of {device.Bodies.Count} bodies")],
        .. (device.Sources ?? []).Select(s => $"{s.What}: {PartDetails.Source(s.Source)}{(s.Where is null ? string.Empty : $", {s.Where}")}")
    ];
}
