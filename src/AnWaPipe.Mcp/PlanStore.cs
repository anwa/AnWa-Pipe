using AnWaPipe.Core.Flow;
using AnWaPipe.Core.Localization;
using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Purchasing;
using AnWaPipe.Core.Rooms;
using AnWaPipe.Core.Settings;

using ModelContextProtocol;

namespace AnWaPipe.Mcp;

/// <summary>
/// The plan files that the tools work on. Every call reads the file again and saves its change at once, so the window
/// of AnWa-Pipe and the server can share an open plan.
/// </summary>
/// <param name="settingsFolder">Folder with the preferences, own parts, prices and measured dimensions of the user.</param>
public sealed class PlanStore(string settingsFolder)
{
    private const int MostSteps = 50;

    private readonly PartLibrary _shop = PartLibrary.Load(PartLibrary.DefaultFolder);
    private readonly Dictionary<string, Stack<(string Before, string After)>> _steps = new(StringComparer.OrdinalIgnoreCase);

    public AppSettings Settings { get; private set; } = new();

    public PartLibrary Library { get; private set; } = null!;

    /// <summary>The devices that the user has added to the library.</summary>
    public IReadOnlyList<DeviceEntry> Devices { get; private set; } = [];

    public CuttingSettings Cutting => Settings.Cutting ?? new CuttingSettings();

    public PurchaseOptions Purchase => Settings.Purchase ?? new PurchaseOptions();

    public FlowSettings Flow => Settings.Flow ?? new FlowSettings();

    /// <summary>Reads the preferences, own parts, prices and measured dimensions, which the user can change at any time.</summary>
    public void Refresh()
    {
        Settings = new SettingsStore(settingsFolder).Load();
        L.SetLanguage(Settings.Language);
        Thread.CurrentThread.CurrentCulture = L.Culture;
        List<PartProblem> problems = [];
        UserCatalog catalog = new CatalogStore(settingsFolder).Load(problems);
        Library = _shop.With(catalog);
        Devices = catalog.Devices;
        if (problems.Count > 0)
        {
            throw new McpException($"The own parts, devices, prices or measured dimensions of the user cannot be read: {string.Join("; ", problems.Select(p => $"{p.File}: {p.Message}"))}");
        }
    }

    public static RoomPlan Load(string file) => PlanFile.Load(Existing(file));

    /// <summary>Changes a plan and saves it.</summary>
    public RoomPlan Change(string file, Func<RoomPlan, RoomPlan> change)
    {
        string before = File.ReadAllText(Existing(file));
        RoomPlan plan = change(PlanFile.Read(before));

        // The change can take a while; what the user saved meanwhile is not overwritten.
        if (File.ReadAllText(file) != before)
        {
            throw new McpException("The file was changed by someone else during this call. Read the plan again and repeat the change.");
        }

        PlanFile.Save(plan, file);
        Stack<(string Before, string After)> steps = Steps(file);
        if (steps.Count < MostSteps)
        {
            steps.Push((before, File.ReadAllText(file)));
        }

        return plan;
    }

    public static void Create(string file, RoomPlan plan)
    {
        Check(file);
        if (File.Exists(file))
        {
            throw new McpException("The file exists already. Choose another name.");
        }

        PlanFile.Save(plan, file);
    }

    public RoomPlan Undo(string file)
    {
        Stack<(string Before, string After)> steps = Steps(Existing(file));
        if (steps.Count == 0)
        {
            throw new McpException("There is no change of this server that can be undone.");
        }

        if (steps.Peek().After != File.ReadAllText(file))
        {
            throw new McpException("The file was changed by someone else after the last change of this server, so it cannot be undone here.");
        }

        RoomPlan plan = PlanFile.Read(steps.Pop().Before);
        PlanFile.Save(plan, file);
        return plan;
    }

    /// <summary>Checks the path of a file that a tool writes.</summary>
    public static string Output(string file, string extension, bool overwrite)
    {
        if (!Path.IsPathFullyQualified(file) || !string.Equals(Path.GetExtension(file), extension, StringComparison.OrdinalIgnoreCase))
        {
            throw new McpException($"The output needs an absolute path with the extension {extension}.");
        }

        return !File.Exists(file) || overwrite ? file : throw new McpException($"{file} exists already. Set overwrite to true to replace it.");
    }

    private Stack<(string Before, string After)> Steps(string file)
    {
        string path = Path.GetFullPath(file);
        if (!_steps.TryGetValue(path, out Stack<(string Before, string After)>? steps))
        {
            _steps[path] = steps = new Stack<(string Before, string After)>();
        }

        return steps;
    }

    private static string Existing(string file)
    {
        Check(file);
        return File.Exists(file) ? file : throw new McpException($"{file} does not exist. Create it with create_plan.");
    }

    private static void Check(string file)
    {
        if (!Path.IsPathFullyQualified(file) || !string.Equals(Path.GetExtension(file), PlanFile.Extension, StringComparison.OrdinalIgnoreCase))
        {
            throw new McpException($"A plan needs an absolute path with the extension {PlanFile.Extension}.");
        }
    }
}
