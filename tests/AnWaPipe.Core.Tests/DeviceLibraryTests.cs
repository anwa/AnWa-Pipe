using System.Text.Json;
using System.Text.RegularExpressions;

using AnWaPipe.Core.Automation;
using AnWaPipe.Core.Checks;
using AnWaPipe.Core.Flow;
using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Localization;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Planning;
using AnWaPipe.Core.Purchasing;
using AnWaPipe.Core.Reports;
using AnWaPipe.Core.Rooms;

namespace AnWaPipe.Core.Tests;

public sealed partial class DeviceLibraryTests
{
    private static readonly PartLibrary s_library = TestParts.Library;

    /// <summary>The files of the examples in the instructions; they are also the test data here.</summary>
    private static LibraryFile[] Examples(string language) =>
        [.. Json().Matches(LibraryPrompt.Create(s_library, language)).Select(m => CatalogStore.Read(m.Groups[1].Value))];

    /// <summary>A filter with a 3D model.</summary>
    internal static DeviceEntry Example => Examples(L.German)[0].Devices![0];

    private static PurchasePlan Purchase(RoomPlan plan) =>
        PurchasePlan.Create(plan, PlanModel.Create(plan, s_library), s_library, new CuttingSettings(), new PurchaseOptions());

    [Theory]
    [InlineData("de")]
    [InlineData("en")]
    public void The_examples_of_the_instructions_are_valid(string language)
    {
        LibraryFile[] files = Examples(language);

        Assert.Equal(2, files.Length);
        IReadOnlyList<CheckedItem> items = [.. files.SelectMany(f => LibraryCheck.Create(s_library, f))];
        Assert.Equal(["EX-500", "EX-90"], items.Select(i => i.Id));
        Assert.All(items, i => Assert.Null(i.Error));
        Assert.DoesNotContain(L.T("The 3D model does not fill the size of the device."), items[0].Hints);
        Assert.DoesNotContain("{{", LibraryPrompt.Create(s_library, language), StringComparison.Ordinal);
    }

    [Fact]
    public void The_shipped_devices_are_valid_and_have_sources()
    {
        IReadOnlyList<DeviceEntry> devices = DeviceLibrary.Shipped();

        Assert.All(devices, d => d.Check());
        Assert.All(devices, d => Assert.NotEmpty(d.Sources!));
        Assert.Equal(devices.Count, devices.Select(d => d.Id).Distinct().Count());
    }

    [Fact]
    public void Wrong_devices_are_refused()
    {
        DeviceEntry device = Example;
        Port port = device.Ports[0];
        DeviceBody body = device.Bodies![0];

        Refused(device with { Ports = [] });
        Refused(device with { Ports = [port with { Position = new Vec3(-110, -400, 900) }] });
        Refused(device with { Ports = [port with { Direction = new Vec3(0, 1, 0) }] });
        Refused(device with { Ports = [port with { Direction = new Vec3(0, -2, 0) }] });
        Refused(device with { IsConfirmed = true });
        Refused(device with { Size = new Vec3(0, 1, 1) });
        Refused(device with { Bodies = [.. device.Bodies, body with { Centre = new Vec3(0, 0, 990) }] });
        Refused(device with { Bodies = [body, body with { Centre = new Vec3(0, 0, 900) }] });
        Refused(device with { Article = device.Article! with { Url = "file:///C:/Windows/System32/calc.exe" } });
        Refused(device with { Article = device.Article! with { Number = "" } });

        static void Refused(DeviceEntry device) => Assert.Throws<PartDataException>(device.Check);
    }

    [Fact]
    public void Own_devices_survive_saving_and_damaged_ones_are_reported()
    {
        string folder = Directory.CreateTempSubdirectory("anwapipe-devices").FullName;
        try
        {
            var store = new CatalogStore(folder);
            UserCatalog catalog = UserCatalog.Empty.Set(Example);
            store.Save(catalog.Devices);
            List<PartProblem> problems = [];

            DeviceEntry read = Assert.Single(store.Load(problems).Devices);

            Assert.Empty(problems);
            Assert.Equal(PlanFile.Write(With(Example)), PlanFile.Write(With(read)));
            store.Save([Example with { Ports = [] }]);
            Assert.Empty(store.Load(problems).Devices);
            Assert.Equal("EX-500", Assert.Single(problems).PartId);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }

        static RoomPlan With(DeviceEntry device) => PlanEditor.Add(PlanTemplates.Empty(), device.ToDevice());
    }

    [Fact]
    public void Importing_again_replaces_only_when_wanted()
    {
        LibraryFile file = new([.. Examples(L.German)[1].Parts!], [Example]);
        (UserCatalog first, int added, IReadOnlyList<PartProblem> left) = UserCatalog.Empty.Import(s_library, file);
        Assert.Equal((2, 0), (added, left.Count));
        Assert.True(first.Knows(file));
        PartLibrary library = s_library.With(first.Parts);
        LibraryFile changed = new([file.Parts![0] with { Supplier = "Neu" }], [Example with { Elevation = 50 }]);

        (UserCatalog kept, added, left) = first.Import(library, changed);
        Assert.Equal((0, 2, 0d), (added, left.Count, kept.Devices[0].Elevation));

        (UserCatalog replaced, added, left) = first.Import(library, changed, replace: true);
        Assert.Equal((2, 0, 50d, "Neu"), (added, left.Count, Assert.Single(replaced.Devices).Elevation, Assert.Single(replaced.Parts).Supplier));

        // A part that is not valid does not remove the one that it should replace.
        (UserCatalog safe, _, left) = first.Import(library, new LibraryFile([file.Parts[0] with { BasedOn = "?" }]), replace: true);
        Assert.Equal("Beispielshop", Assert.Single(safe.Parts).Supplier);
        Assert.Single(left);
    }

    [Fact]
    public void Text_around_the_answer_of_an_AI_does_not_matter_and_an_empty_one_is_refused()
    {
        Assert.Equal(1, CatalogStore.Read("Hier ist das Ergebnis:\n```json\n{ \"devices\": [ { \"id\": \"A\", \"name\": { \"de\": \"A\", \"en\": \"A\" }, \"shape\": \"box\", \"size\": [1, 1, 1], \"ports\": [] } ] }\n```\nViel Erfolg!").Count);
        Assert.Throws<PartDataException>(() => CatalogStore.Read("Das geht leider nicht."));
        Assert.Throws<PartDataException>(() => CatalogStore.Read("{ }"));
        Assert.Throws<JsonException>(() => CatalogStore.Read("{ \"devices\": [ { \"id\": 1 } ] }"));
    }

    [Theory]
    [InlineData(PortType.Spigot, PlanParts.Coupling, 1)]
    [InlineData(PortType.MaleThread112, PlanParts.FemaleAdapter112, 2)]
    public void Spigots_and_male_threads_get_their_part(PortType type, string part, double stopToStop)
    {
        PlanModel model = PlanModel.Create(Run(type), s_library);

        Assert.Empty(model.Problems);
        PlacedFitting fitting = Assert.Single(model.Fittings).Fitting;
        Assert.Equal(part, fitting.Fitting.Id);

        // Coupling: 66 - 2 x 32 mm between its stops. Adapter: 63 - 31 - 30 mm between the stop of the pipe and the end of the thread.
        double between = type == PortType.Spigot ? 66 - 64 : 63 - 61;
        Assert.Equal(stopToStop, type == PortType.Spigot ? between / 2 : between);
        Assert.Equal(1000 - between + 31, Assert.Single(model.Pipes).Pipe.Length.Cut, 6);
        Assert.Contains(Enumerable.Range(0, fitting.Fitting.Connections.Count), i => (fitting.StopPoint(i) - new Vec3(1000, 1000, 1000)).Length < 1e-6);
    }

    [Fact]
    public void A_connection_without_a_part_is_reported_until_the_library_has_one()
    {
        RoomPlan plan = Run(PortType.MaleThread2);
        Assert.Contains(PlanModel.Create(plan, s_library).Problems, p => p.IsError);

        Part original = s_library[PlanParts.FemaleAdapter112];
        PartData own = original.Data with { Id = "X-2", Thread = "2\"", BasedOn = original.Id, Supplier = "X", Articles = [new Article("X-2", 1)] };
        PlanModel model = PlanModel.Create(plan, s_library.With([own]));

        Assert.Empty(model.Problems);
        Assert.Equal("X-2", Assert.Single(model.Fittings).Fitting.Fitting.Id);
    }

    [Fact]
    public void A_glued_spigot_counts_as_a_joint() =>
        Assert.Equal(Purchase(Run(PortType.Socket)).Joints + 1, Purchase(Run(PortType.Spigot)).Joints);

    [Fact]
    public void Waiting_parts_count_in_the_shopping_list_until_they_are_installed()
    {
        const string Valve = PlanParts.BallValve;
        RoomPlan plan = Run(PortType.Socket);
        decimal before = Purchase(plan).Total;
        Article article = s_library[Valve].Data.Articles[0];

        RoomPlan waiting = PlanExtras.Add(PlanExtras.Add(plan, new ExtraItem(1, Valve)), new ExtraItem(1, Valve));

        Assert.Equal(2, Assert.Single(waiting.Extras!).Quantity);
        PurchasePlan purchase = Purchase(waiting);
        Assert.Equal(before + (2 * article.Price), purchase.Total);
        Assert.Equal(2, Assert.Single(purchase.Rows, r => r.Part?.Id == Valve).Quantity);
        Assert.Equal(new WaitingRow(s_library[Valve].Name, article.Number, 2, article.Price), Assert.Single(purchase.Waiting));

        RoomPlan installed = PlanEditor.AddPart(waiting, 1, new InlinePart(Valve, 0, 1500));
        Assert.Equal(1, Assert.Single(installed.Extras!).Quantity);
        Assert.Equal(2, Assert.Single(Purchase(installed).Rows, r => r.Part?.Id == Valve).Quantity);
        Assert.Null(PlanEditor.AddPart(installed, 1, new InlinePart(Valve, 0, 1200)).Extras);
        Assert.Null(PlanExtras.SetQuantity(waiting, 0, 0).Extras);
        Assert.Throws<PlanException>(() => PlanExtras.SetQuantity(waiting, 0, 100_000));
    }

    [Fact]
    public void Waiting_pipes_and_glue_join_the_row_of_their_article()
    {
        RoomPlan plan = Run(PortType.Socket);
        PurchaseRow pipe = Purchase(plan).Rows.First(r => r.Part?.Id == PlanParts.Pipe);
        PurchaseRow glue = Purchase(plan).Rows.First(r => r.Part?.Id == "AZ0HTC.KLE");
        plan = PlanExtras.Add(plan, new ExtraItem(3, PlanParts.Pipe, pipe.Article.Number));
        plan = PlanExtras.Add(plan, new ExtraItem(1, "AZ0HTC.KLE", glue.Article.Number));

        PurchasePlan purchase = Purchase(plan);

        Assert.Equal(pipe.Quantity + 3, Assert.Single(purchase.Rows, r => r.Article.Number == pipe.Article.Number).Quantity);
        Assert.Equal(glue.Quantity + 1, Assert.Single(purchase.Rows, r => r.Article.Number == glue.Article.Number).Quantity);
    }

    [Fact]
    public void Devices_with_a_price_count_whether_they_are_installed_or_not()
    {
        RoomPlan plan = Run(PortType.Socket);
        decimal before = Purchase(plan).Total;
        Device device = Example.ToDevice();
        plan = PlanExtras.Add(plan, new ExtraItem(2, Device: device));
        Assert.Equal(before + 998, Purchase(plan).Total);

        plan = PlanEditor.Place(PlanExtras.TakeDevice(plan, device.Name), device);

        Assert.Equal(1, Assert.Single(plan.Extras!).Quantity);
        PurchasePlan purchase = Purchase(plan);
        Assert.Equal((before + 998, 2), (purchase.Total, Assert.Single(purchase.Rows, r => r.Article.Number == "EX-500").Quantity));

        // Without a price the user owns it already.
        RoomPlan owned = PlanExtras.Add(Run(PortType.Socket), new ExtraItem(1, Device: device with { Article = device.Article! with { Price = null } }));
        Assert.Equal(before, Purchase(owned).Total);
        var model = PlanModel.Create(plan, s_library);
        Report report = PlanReport.Create(plan, model, purchase, PlanCheck.Create(plan, model, s_library, new FlowSettings()));
        Assert.Equal(L.T("Not installed yet"), report.Tables[^1].Title);
    }

    [Fact]
    public void A_plan_keeps_extras_and_3D_models_and_older_programs_refuse_it()
    {
        RoomPlan plan = PlanEditor.Place(PlanTemplates.Empty(), Example.ToDevice());
        plan = PlanExtras.Add(PlanExtras.Add(plan, new ExtraItem(2, PlanParts.Elbow)), new ExtraItem(1, Device: Example.ToDevice()));

        string json = PlanFile.Write(plan);

        Assert.Equal(json, PlanFile.Write(PlanFile.Read(json)));
        Assert.Contains("\"version\": 5", json, StringComparison.Ordinal);
        Assert.Contains("\"version\": 5", PlanFile.Write(Run(PortType.Spigot)), StringComparison.Ordinal);
        Assert.Contains("\"version\": 1", PlanFile.Write(Run(PortType.Socket)), StringComparison.Ordinal);
        Assert.Throws<PlanException>(() => PlanFile.Read(json.Replace("https://example.com/ex-500", "calc.exe", StringComparison.Ordinal)));
        Assert.Throws<PlanException>(() => PlanFile.Read(json.Replace("\"quantity\": 2", "\"quantity\": 0", StringComparison.Ordinal)));
    }

    [Fact]
    public void An_unknown_waiting_part_is_reported_and_not_bought()
    {
        RoomPlan plan = PlanExtras.Add(Run(PortType.Socket), new ExtraItem(1, "gone"));

        Assert.Contains(PlanModel.Create(plan, s_library).Problems, p => p.IsError && p.Message.Contains("gone", StringComparison.Ordinal));
        Assert.DoesNotContain(Purchase(plan).Rows, r => r.Article.Number == "gone");
    }

    [Fact]
    public void A_3D_model_follows_turns_and_sizes_and_gives_the_space_of_the_device()
    {
        Device device = Example.ToDevice() with { Id = 1, Turns = 1, Position = new Vec3(1000, 1000, 0) };
        RoomPlan plan = PlanEditor.Add(PlanTemplates.Empty(), device);

        Assert.Equal(device.Bodies!.Count, device.Boxes.Count);
        Assert.All(device.Boxes, b => Assert.True(device.Bounds.Contains(b)));

        // Beside the valve the space above the tank is free.
        Assert.DoesNotContain(device.Boxes, b => b.Intersects(Box3.Around(new Vec3(1200, 1200, 950), new Vec3(1210, 1210, 990))));

        Device larger = PlanEditor.Resize(plan, 1, device.Size * 2).Devices[0];
        Assert.Equal(device.Bodies[1].Size * 2, larger.Bodies![1].Size);
        Assert.Equal(device.Bodies[1].Centre * 2, larger.Bodies[1].Centre);
    }

    [Fact]
    public void The_menu_shows_own_devices_first_and_those_of_a_pool_only_with_one()
    {
        DeviceEntry skimmer = Example with { Id = "S", Name = new LocalText("S", "S"), Mount = new Mount(true, MountSide.Front, 100, 100) };

        Assert.Equal(Example.Name.De, DeviceLibrary.For(PlanTemplates.Empty(), [Example, skimmer])[0].Name);
        Assert.DoesNotContain(DeviceLibrary.For(PlanTemplates.Empty(), [Example, skimmer]), d => d.Name == "S");
        Assert.Contains(DeviceLibrary.For(PlanTemplates.ExampleWithPool(), [Example, skimmer]), d => d.Name == "S");
    }

    /// <summary>One vertical run of 1000 mm from a connection of a type to a socket.</summary>
    private static RoomPlan Run(PortType type)
    {
        RoomPlan plan = PlanTemplates.Empty();
        plan = PlanEditor.Add(PlanEditor.Add(plan, Stub(new Vec3(1000, 1000, 1000), Vec3.UnitZ, type)), Stub(new Vec3(1000, 1000, 2000), -Vec3.UnitZ, PortType.Socket));
        return plan with { Routes = [new PipeRoute(1, "Run", new PortEnd(1, 0), new PortEnd(2, 0), [new(1000, 1000, 1000), new(1000, 1000, 2000)], [])] };

        static Device Stub(Vec3 port, Vec3 direction, PortType type) =>
            new(0, "Stub", DeviceShape.Box, new Vec3(10, 10, 10), port - new Vec3(0, 0, 5) - (direction * 5), 0, [new Port("P", new Vec3(0, 0, 5) + (direction * 5), direction, type)]);
    }

    [GeneratedRegex("```json\\n(.*?)```", RegexOptions.Singleline)]
    private static partial Regex Json();
}
