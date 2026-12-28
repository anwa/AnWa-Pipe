using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Rooms;
using AnWaPipe.Core.SolidCraft;

using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace AnWaPipe.Mcp;

/// <summary>The MCP server of AnWa-Pipe, which talks to one client over the standard input and output.</summary>
public static class PlanServer
{
    private const string Instructions = """
        AnWa-Pipe plans the PVC-U pipework (50 mm) of a swimming pool: technical room, devices, pipe runs with exact cut
        lengths, prices, flow, checks and drawings. All lengths are millimetres; X runs from the left to the right wall,
        Y from the front to the back wall, Z up from the floor.
        A plan is a file. Every tool reads it again and saves its change at once, and an open AnWa-Pipe window shows the
        change by itself. Ask the user for the real sizes of the room and the devices instead of inventing them.
        Usual way: create_plan, set_room, set_pool, add_device for every device, compare_variants, apply_variant,
        check_plan, read_lists. For a device or part that is missing, call describe_library_format, write a library file
        with the data sheet of the user and check it with check_library_file; the user imports it in the window. The user decides on a variant. Take lengths, prices and article numbers only from the
        tools. Dimensions that are not confirmed have to be measured before cutting, and the checks do not replace a
        specialist for the safety of drains and electricity.
        """;

    private static readonly JsonSerializerOptions s_json = new(McpJsonUtilities.DefaultOptions) { Converters = { new JsonStringEnumConverter() } };

    /// <param name="settingsFolder">Folder with the preferences and the measured dimensions of the user.</param>
    public static async Task RunAsync(string settingsFolder, CancellationToken cancellation = default)
    {
        await using var transport = new StdioServerTransport("AnWa-Pipe");
        await using McpServer server = Create(transport, settingsFolder);
        await server.RunAsync(cancellation).ConfigureAwait(false);
    }

    internal static McpServer Create(ITransport transport, string settingsFolder)
    {
        var store = new PlanStore(settingsFolder);
        var tools = new PlanTools(store);
        var turn = new SemaphoreSlim(1);
        var collection = new McpServerPrimitiveCollection<McpServerTool>();
        foreach (MethodInfo method in typeof(PlanTools).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(m => m.GetCustomAttribute<McpServerToolAttribute>() is not null))
        {
            var options = new McpServerToolCreateOptions { SerializerOptions = s_json };
            collection.Add(new Turn(method.IsStatic ? McpServerTool.Create(method, options: options) : McpServerTool.Create(method, tools, options), store, turn));
        }

        return McpServer.Create(transport, new McpServerOptions
        {
            ServerInfo = new Implementation { Name = "AnWa-Pipe", Version = typeof(PlanServer).Assembly.GetName().Version!.ToString(3) },
            ServerInstructions = Instructions,
            ToolCollection = collection
        });
    }

    /// <summary>Runs one tool after the other with the current preferences and turns problems into messages for the client.</summary>
    private sealed class Turn(McpServerTool tool, PlanStore store, SemaphoreSlim turn) : DelegatingMcpServerTool(tool)
    {
        public override async ValueTask<CallToolResult> InvokeAsync(RequestContext<CallToolRequestParams> request, CancellationToken cancellationToken = default)
        {
            await turn.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                store.Refresh();
                return await base.InvokeAsync(request, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is PlanException or PartDataException or McpException or SolidCraftException or IOException or UnauthorizedAccessException or JsonException or ArgumentException)
            {
                return new CallToolResult { IsError = true, Content = [new TextContentBlock { Text = exception.Message }] };
            }
            finally
            {
                turn.Release();
            }
        }
    }
}
