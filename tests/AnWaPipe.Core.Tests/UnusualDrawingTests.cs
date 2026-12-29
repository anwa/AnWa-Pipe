using AnWaPipe.Core.Drawings;
using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Rooms;
using AnWaPipe.Core.SolidCraft;

namespace AnWaPipe.Core.Tests;

/// <summary>A class of its own, so that it runs beside the other test with SolidCraft.</summary>
public sealed class UnusualDrawingTests
{
    /// <summary>Openings in every wall, turned devices with equal and long names, a clip, a valve, couplings and pipe runs over several sheets.</summary>
    private static RoomPlan Plan()
    {
        RoomPlan stairs = DrawingTests.Stairs(8, 700);
        Room room = stairs.Room with
        {
            Width = 2500,
            Openings =
            [
                new Opening(Wall.Front, 300, 900, 0, stairs.Room.Height),
                new Opening(Wall.Back, 1000, 600, 900, 500),
                new Opening(Wall.Back, 2500, 600, 900, 500),
                new Opening(Wall.Left, 1500, 500, 1000, 400),
                new Opening(Wall.Right, 1200, 800, 0, 1900)
            ]
        };
        IReadOnlyList<Device> templates = PlanTemplates.Devices();
        Part clip = TestParts.Library.Parts.First(p => p.Data.Kind == PartKind.PipeClip && p.Connections[0].Diameter == 50);
        RoomPlan plan = stairs with
        {
            Name = "Plan mit einem sehr langen Namen / \"Umlaute äöüß\" & Zeichen",
            Room = room,
            Routes = [stairs.Routes[0] with { Parts = [new InlinePart(clip.Id, 0, 300), new InlinePart("AK0950.000.050", 2, 1100, 1)] }]
        };
        foreach (Device device in new[]
        {
            templates[0] with { Name = "Pumpe", Position = new Vec3(2000, 1500, 0), Turns = 1 },
            templates[0] with { Name = "Pumpe", Position = new Vec3(3000, 1500, 200), Turns = 2 },
            templates[4] with { Position = new Vec3(4000, 1300, 800), Turns = 1 },
            templates[^1] with { Position = new Vec3(5000, 1500, 0) },
            templates[1] with { Position = new Vec3(4900, 2200, 0), Turns = 3 },
            DeviceLibraryTests.Example.ToDevice() with { Position = new Vec3(1000, 1900, 0), Turns = 1 }
        })
        {
            plan = PlanEditor.Add(plan, device);
        }

        // Devices that are turned freely: a box, one with a head, a lying tube and one with a 3D model.
        foreach ((string name, int axis, double angle) in new[] { ("Pumpe", 2, 15.0), (templates[1].Name, 0, 15), (templates[4].Name, 1, 30), (DeviceLibraryTests.Example.ToDevice().Name, 1, -15) })
        {
            plan = DeviceTurning.Turn(plan, plan.Devices.Last(d => d.Name == name).Id, axis, angle);
        }

        // A straight run that needs couplings, along the back wall.
        int[] ends = [plan.Devices.Max(d => d.Id) + 1, plan.Devices.Max(d => d.Id) + 2];
        double last = room.Length - 100;
        static Device End(int id, double x, Vec3 direction) => new(
            id, "Ende", DeviceShape.Box, new Vec3(10, 60, 60), new Vec3(x, 2400, 1500), 0, [new Port("Rohr", direction * 5, direction, PortType.Socket)]);
        return plan with
        {
            Devices = [.. plan.Devices, End(ends[0], 100, Vec3.UnitX), End(ends[1], last, -Vec3.UnitX)],
            Routes = [.. plan.Routes, new PipeRoute(2, "Leitung mit einem langen Namen, der nicht passt", new PortEnd(ends[0], 0), new PortEnd(ends[1], 0), [new Vec3(105, 2400, 1500), new Vec3(last - 5, 2400, 1500)], [])]
        };
    }

    [Fact]
    public void Every_label_has_its_place()
    {
        DrawingSet set = DrawingTests.Drawings(Plan());

        Assert.True(set.Exploded.Count > 2);
        Assert.Contains(set.Exploded.SelectMany(s => s.Parts), p => p.Part.Id == PlanParts.Coupling);
        Assert.DoesNotContain(set.Bodies, b => b.Name.StartsWith("Freifläche", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ExportWritesAnUnusualPlan()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("ANWAPIPE_INTEGRATION") == "1", "ANWAPIPE_INTEGRATION is not set.");

        // With ANWAPIPE_DRAWINGS=<folder> the files are kept, to look at them.
        string? keep = Environment.GetEnvironmentVariable("ANWAPIPE_DRAWINGS");
        string folder = keep is { Length: > 0 } ? keep : Directory.CreateTempSubdirectory("AnWa-Pipe-Test-").FullName;
        try
        {
            ExportResult result = await new SolidCraftExporter(new SolidCraftCli(SolidCraftCli.DefaultExecutable))
                .ExportAsync(DrawingTests.Drawings(Plan()), Path.Combine(folder, "unusual.pdf"), withModels: true, null, TestContext.Current.CancellationToken);

            Assert.True(new FileInfo(result.Drawing).Length > 10_000);
        }
        finally
        {
            if (folder != keep)
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }
}
