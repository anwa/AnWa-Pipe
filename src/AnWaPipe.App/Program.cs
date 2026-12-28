using AnWaPipe.Core.Settings;
using AnWaPipe.Mcp;

namespace AnWaPipe;

public static class Program
{
    /// <summary>Starts the window, or with <c>--mcp</c> the server that Claude uses, without any window.</summary>
    [STAThread]
    public static void Main(string[] args)
    {
        if (args.Contains("--mcp"))
        {
            PlanServer.RunAsync(SettingsFolder(args)).GetAwaiter().GetResult();
            return;
        }

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }

    /// <summary>For trials, <c>--settings folder</c> keeps the preferences of the user untouched.</summary>
    public static string SettingsFolder(string[] args)
    {
        int option = Array.IndexOf(args, "--settings");
        return option >= 0 && option + 1 < args.Length ? args[option + 1] : SettingsStore.DefaultFolder;
    }
}
