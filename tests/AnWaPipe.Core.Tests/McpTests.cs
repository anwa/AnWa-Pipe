using System.IO.Pipelines;
using System.Text.Json;

using AnWaPipe.Core.Geometry;
using AnWaPipe.Core.Rooms;
using AnWaPipe.Mcp;

using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace AnWaPipe.Core.Tests;

/// <summary>Uses the server as Claude does: through the protocol, with files in a temporary folder.</summary>
public sealed class McpTests : IAsyncLifetime
{
    private readonly string _folder = Directory.CreateTempSubdirectory("anwapipe-mcp").FullName;
    private readonly CancellationTokenSource _stop = new();
    private McpServer? _server;
    private McpClient? _client;
    private Task? _running;

    private string Plan => Path.Combine(_folder, "Test.anwapipe");

    public async ValueTask InitializeAsync()
    {
        Pipe toServer = new();
        Pipe toClient = new();
        _server = PlanServer.Create(new StreamServerTransport(toServer.Reader.AsStream(), toClient.Writer.AsStream()), _folder);
        _running = _server.RunAsync(_stop.Token);
        _client = await McpClient.CreateAsync(new StreamClientTransport(toServer.Writer.AsStream(), toClient.Reader.AsStream()), cancellationToken: _stop.Token);
    }

    public async ValueTask DisposeAsync()
    {
        await _client!.DisposeAsync();
        await _stop.CancelAsync();
        try
        {
            await _running!;
        }
        catch (OperationCanceledException)
        {
            // The usual end.
        }

        await _server!.DisposeAsync();
        _stop.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public async Task DescribesAllTools()
    {
        IList<McpClientTool> tools = await _client!.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(37, tools.Count);
        Assert.All(tools, t => Assert.False(string.IsNullOrWhiteSpace(t.Description)));
        Assert.Contains("millimetres", _client.ServerInstructions, StringComparison.Ordinal);
        Assert.Contains("\"Balanced\"", tools.Single(t => t.Name == "apply_variant").JsonSchema.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task PlansARoomFromTheBeginning()
    {
        await Call("create_plan", new() { ["file"] = Plan, ["name"] = "Mein Pool" });
        await Call("set_room", new() { ["file"] = Plan, ["length"] = 3500, ["openings"] = new[] { new { wall = "Front", offset = 2500, width = 800, sill = 0, height = 2000 } } });
        await Call("set_pool", new() { ["file"] = Plan });
        string templates = await Call("list_device_templates", []);
        string[] names = [.. templates.Split('\n').Select(l => l.Split(':')[0])];
        foreach (Device device in PlanTemplates.Devices().Concat(PlanTemplates.PoolDevices()))
        {
            Assert.Contains(device.Name, names);
        }

        foreach (Device device in PlanTemplates.ExampleWithPool().Devices)
        {
            Dictionary<string, object?> values = new() { ["file"] = Plan, ["name"] = device.Name };
            values["template"] = PlanTemplates.PoolDevices().Concat(PlanTemplates.Devices()).First(d => d.Function == device.Function && (d.Mount is null) == (device.Mount is null)).Name;
            await Call("add_device", values);
        }

        RoomPlan plan = PlanFile.Load(Plan);
        Assert.Equal("Mein Pool", plan.Name);
        Assert.Equal(3500, plan.Room.Length);
        Assert.Single(plan.Room.Openings);
        Assert.NotNull(plan.Pool);
        Assert.Equal(PlanTemplates.ExampleWithPool().Devices.Count, plan.Devices.Count);
    }

    [Fact]
    public async Task ComparesAndAppliesVariants()
    {
        await Call("create_plan", new() { ["file"] = Plan, ["template"] = "ExampleWithPool" });
        string before = File.ReadAllText(Plan);

        Assert.Contains("Balanced", await Call("compare_variants", new() { ["file"] = Plan }), StringComparison.Ordinal);
        Assert.Equal(before, File.ReadAllText(Plan));

        Assert.Contains("Problems: none", await Call("apply_variant", new() { ["file"] = Plan }), StringComparison.Ordinal);
        Assert.NotEqual(before, File.ReadAllText(Plan));

        await Call("undo", new() { ["file"] = Plan });
        Assert.Equal(before, File.ReadAllText(Plan));
    }

    [Fact]
    public async Task NamesSmallOffsetsAndMovesNothing()
    {
        await Call("create_plan", new() { ["file"] = Plan, ["template"] = "ExampleRoom" });
        string before = File.ReadAllText(Plan);

        Assert.Contains("saves 1 elbows", await Call("find_offsets", new() { ["file"] = Plan }), StringComparison.Ordinal);
        Assert.Equal(before, File.ReadAllText(Plan));
    }

    [Fact]
    public async Task AlignsTwoConnectionsWhenTheUserSaysWhatMoves()
    {
        await Call("create_plan", new() { ["file"] = Plan });
        foreach ((string name, int x, int z) in new[] { ("A", 700, 800), ("B", 2100, 830) })
        {
            await Call("add_device", new() { ["file"] = Plan, ["template"] = "Elektrolysezelle", ["name"] = name, ["x"] = x, ["y"] = 500, ["z"] = z });
        }

        string before = File.ReadAllText(Plan);
        Dictionary<string, object?> both = new() { ["file"] = Plan, ["fromConnection"] = "device 1 port 1", ["toConnection"] = "device 2 port 0" };
        Assert.Contains("Z: 30 mm apart, can move: \"A\", \"B\"", await Call("align_connections", both), StringComparison.Ordinal);
        Assert.Equal(before, File.ReadAllText(Plan));

        await Call("align_connections", new(both) { ["axis"] = "Z", ["move"] = "B" });
        Assert.Equal(800, PlanFile.Load(Plan).FindDevice(2)!.Position.Z);
        Assert.Contains("Aligned", await Call("align_connections", both), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TurnsADeviceFreely()
    {
        await Call("create_plan", new() { ["file"] = Plan, ["template"] = "ExampleRoom" });
        Device pump = PlanFile.Load(Plan).Devices.Single(d => d.Function == DeviceFunction.Pump);
        Dictionary<string, object?> turn = new() { ["file"] = Plan, ["device"] = pump.Id, ["axis"] = "x", ["degrees"] = 15 };
        Assert.Contains("turned freely", await Call("turn_device", turn), StringComparison.Ordinal);
        Device turned = PlanFile.Load(Plan).FindDevice(pump.Id)!;
        Assert.Equal(15, DeviceTurning.Inclination(turned), 6);
        Assert.Equal(pump.Bounds.Min.Z, turned.Bounds.Min.Z, 4);

        await Call("update_device", new() { ["file"] = Plan, ["device"] = pump.Id, ["z"] = 100 });
        Assert.Equal(100, PlanFile.Load(Plan).FindDevice(pump.Id)!.Bounds.Min.Z, 4);
        await Call("update_device", new() { ["file"] = Plan, ["device"] = pump.Id, ["turns"] = 1 });
        Assert.Null(PlanFile.Load(Plan).FindDevice(pump.Id)!.Attitude);
    }

    [Fact]
    public async Task ChangesPipesAndParts()
    {
        await Call("create_plan", new() { ["file"] = Plan, ["template"] = "ExampleRoom" });
        RoomPlan plan = PlanFile.Load(Plan);
        PipeRoute route = plan.Routes[0];
        await Call("remove_pipe_run", new() { ["file"] = Plan, ["route"] = route.Id });
        var start = (PortEnd)route.Start;
        var end = (PortEnd)route.End;
        await Call("connect", new() { ["file"] = Plan, ["fromDevice"] = start.Device, ["fromPort"] = start.Port, ["toDevice"] = end.Device, ["toPort"] = end.Port });
        plan = PlanFile.Load(Plan);
        Assert.True(PlanEditor.IsConnected(plan, start.Device, start.Port));
        Assert.True(PlanEditor.IsConnected(plan, end.Device, end.Port));

        Device pump = plan.Devices.Single(d => d.Function == DeviceFunction.Pump);
        await Call("update_device", new() { ["file"] = Plan, ["device"] = pump.Id, ["name"] = "Pumpe neu", ["x"] = pump.Position.X + 10 });
        Device moved = PlanFile.Load(Plan).FindDevice(pump.Id)!;
        Assert.Equal(("Pumpe neu", pump.Position.X + 10), (moved.Name, moved.Position.X));
        Assert.Contains(" | ", await Call("read_lists", new() { ["file"] = Plan, ["table"] = 0 }), StringComparison.Ordinal);
    }

    [Fact]
    public async Task BuildsAPipeRunPartByPart()
    {
        await Call("create_plan", new() { ["file"] = Plan, ["template"] = "ExampleRoom" });
        RoomPlan plan = PlanFile.Load(Plan);
        int id = plan.Routes[0].Id;
        var start = (PortEnd)plan.Routes[0].Start;
        await Call("remove_pipe_run", new() { ["file"] = Plan, ["route"] = id });
        string at = $"device {start.Device} port {start.Port}";
        IReadOnlyList<PartOffer> first = PlanBuilder.Offers(PlanFile.Load(Plan), TestParts.Library, new PortTarget(start.Device, start.Port));

        string text = await Call("attach_part", new() { ["file"] = Plan, ["connection"] = at, ["part"] = first[0].Part.Id });
        int run = PlanFile.Load(Plan).Routes[^1].Id;
        Assert.Contains($"\"run {run} end\"", text, StringComparison.Ordinal);
        if (first[0].Part.Id != PlanParts.Pipe)
        {
            await Call("attach_part", new() { ["file"] = Plan, ["connection"] = $"run {run} end", ["part"] = PlanParts.Pipe });
        }

        await Call("attach_part", new() { ["file"] = Plan, ["connection"] = $"run {run} end", ["part"] = PlanParts.BallValve });
        await Call("update_part", new() { ["file"] = Plan, ["route"] = run, ["part"] = 0, ["newPart"] = PlanParts.Coupling });
        await Call("set_pipe_length", new() { ["file"] = Plan, ["route"] = run, ["piece"] = 0, ["length"] = 300 });
        Assert.Contains("L = 300 mm", await Call("list_pieces", new() { ["file"] = Plan, ["route"] = run }), StringComparison.Ordinal);
        Assert.Equal(PlanParts.Coupling, Assert.Single(PlanFile.Load(Plan).FindRoute(run)!.Parts).PartId);

        await Call("remove_pieces", new() { ["file"] = Plan, ["route"] = run, ["pieces"] = new[] { 0 } });
        Assert.DoesNotContain(PlanModel.Create(PlanFile.Load(Plan), TestParts.Library).Pipes, p => p.Route == run);
    }

    [Fact]
    public async Task TurnsFittingsAndFixesClips()
    {
        await Call("create_plan", new() { ["file"] = Plan, ["template"] = "ExampleRoom" });
        PipeRoute old = PlanFile.Load(Plan).Routes[0];
        await Call("remove_pipe_run", new() { ["file"] = Plan, ["route"] = old.Id });
        var start = (PortEnd)old.Start;
        PartOffer first = PlanBuilder.Offers(PlanFile.Load(Plan), TestParts.Library, new PortTarget(start.Device, start.Port))[0];
        await Call("attach_part", new() { ["file"] = Plan, ["connection"] = $"device {start.Device} port {start.Port}", ["part"] = first.Part.Id });
        int run = PlanFile.Load(Plan).Routes[^1].Id;
        foreach (string part in first.Part.Id == PlanParts.Pipe ? Array.Empty<string>() : [PlanParts.Pipe])
        {
            await Call("attach_part", new() { ["file"] = Plan, ["connection"] = $"run {run} end", ["part"] = part });
        }

        string text = await Call("attach_part", new() { ["file"] = Plan, ["connection"] = $"run {run} end", ["part"] = PlanParts.Elbow, ["angle"] = 30 });
        Assert.Contains("slanted", text, StringComparison.Ordinal);
        await Call("attach_part", new() { ["file"] = Plan, ["connection"] = $"run {run} end", ["part"] = PlanParts.Pipe });
        string[] pieces = (await Call("list_pieces", new() { ["file"] = Plan, ["route"] = run })).Split('\n');
        int elbow = Array.FindIndex(pieces, p => p.Contains(PlanParts.Elbow, StringComparison.Ordinal));
        Assert.EndsWith("turned to 30°", pieces[elbow], StringComparison.Ordinal);
        await Call("turn_piece", new() { ["file"] = Plan, ["route"] = run, ["piece"] = elbow, ["angle"] = 45 });
        Assert.Contains("turned to 45°", await Call("list_pieces", new() { ["file"] = Plan, ["route"] = run }), StringComparison.Ordinal);

        // The first pipe is held by its device, so the user has to decide.
        PipeRoute route = PlanFile.Load(Plan).FindRoute(run)!;
        Vec3 middle = (route.Points[0] + route.Points[1]) * 0.5;
        await Call("add_part", new() { ["file"] = Plan, ["route"] = run, ["section"] = 0, ["coordinate"] = middle[route.Axis(0)], ["part"] = "AF0812.000.050" });
        Surface face = PlanBuilder.SurfacesFor(PlanFile.Load(Plan), TestParts.Library, run, 0)[0].Surface;
        await Refused("fix_clip", new() { ["file"] = Plan, ["route"] = run, ["part"] = 0, ["surface"] = face.ToString() });
        text = await Call("fix_clip", new() { ["file"] = Plan, ["route"] = run, ["part"] = 0, ["surface"] = face.ToString(), ["moveDevices"] = new[] { start.Device } });
        Assert.Contains($"fixed to {face.ToString().ToLowerInvariant()}", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProtectsFiles()
    {
        await Call("create_plan", new() { ["file"] = Plan });
        await Refused("create_plan", new() { ["file"] = Plan });
        await Refused("read_plan", new() { ["file"] = Path.Combine(_folder, "Missing.anwapipe") });
        await Refused("read_plan", new() { ["file"] = Path.Combine(_folder, "settings.json") });
        await Refused("read_plan", new() { ["file"] = "Test.anwapipe" });

        string output = Path.Combine(_folder, "Lists.xlsx");
        await Refused("export_lists", new() { ["file"] = Plan, ["output"] = Path.Combine(_folder, "Lists.exe") });
        await Call("export_lists", new() { ["file"] = Plan, ["output"] = output });
        await Refused("export_lists", new() { ["file"] = Plan, ["output"] = output });
        await Call("export_lists", new() { ["file"] = Plan, ["output"] = output, ["overwrite"] = true });

        // What the user saves in between is not undone.
        await Call("set_room", new() { ["file"] = Plan, ["length"] = 4000 });
        PlanFile.Save(PlanFile.Load(Plan) with { Name = "Changed" }, Plan);
        await Refused("undo", new() { ["file"] = Plan });
        Assert.Equal("Changed", PlanFile.Load(Plan).Name);
        await Refused("remove_device", new() { ["file"] = Plan, ["device"] = 99 });
        await Refused("set_room", new() { ["file"] = Plan, ["length"] = -1 });
    }

    private async Task<string> Call(string tool, Dictionary<string, object?> arguments)
    {
        CallToolResult result = await _client!.CallToolAsync(tool, arguments, cancellationToken: TestContext.Current.CancellationToken);
        string text = ((TextContentBlock)result.Content[0]).Text;
        Assert.True(result.IsError is not true, $"{tool} {JsonSerializer.Serialize(arguments)}: {text}");
        return text;
    }

    private async Task Refused(string tool, Dictionary<string, object?> arguments)
    {
        CallToolResult result = await _client!.CallToolAsync(tool, arguments, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(result.IsError);
        Assert.DoesNotContain("An error occurred", ((TextContentBlock)result.Content[0]).Text, StringComparison.Ordinal);
    }
}
