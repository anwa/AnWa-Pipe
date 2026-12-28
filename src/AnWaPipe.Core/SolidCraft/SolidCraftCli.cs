using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;

namespace AnWaPipe.Core.SolidCraft;

/// <summary>SolidCraft is missing, refused a step or gave an unexpected answer.</summary>
public sealed class SolidCraftException : Exception
{
    public SolidCraftException(string message)
        : base(message)
    {
    }

    public SolidCraftException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>One command of a SolidCraft script.</summary>
public sealed record SolidCraftCommand(string Id, JsonObject Parameters)
{
    public static string ToScript(IEnumerable<SolidCraftCommand> commands)
    {
        var steps = new JsonArray();
        foreach (SolidCraftCommand command in commands)
        {
            steps.Add((JsonNode)new JsonObject { ["command"] = command.Id, ["params"] = command.Parameters.DeepClone() });
        }

        return new JsonObject { ["commands"] = steps }.ToJsonString();
    }
}

/// <summary>Runs command scripts with the SolidCraft command line, without an open SolidCraft window.</summary>
public sealed class SolidCraftCli(string executable)
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromMinutes(2);

    public static string DefaultExecutable { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "SolidCraft", "solidcraft-cli.exe");

    public bool IsAvailable => File.Exists(executable);

    /// <summary>Runs a script and returns the result of every command.</summary>
    /// <param name="input">Design to start from, or null for an empty one.</param>
    /// <param name="arguments">Further arguments, for example --save or --out with a path.</param>
    public async Task<JsonArray> RunAsync(IReadOnlyCollection<SolidCraftCommand> commands, string? input, IEnumerable<string> arguments, CancellationToken cancellationToken = default)
    {
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (string argument in new[] { "run", "-", "--results" }.Concat(input is null ? [] : ["--in", input]).Concat(arguments))
        {
            start.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = start };
        try
        {
            process.Start();
        }
        catch (Win32Exception exception)
        {
            throw new SolidCraftException($"SolidCraft could not be started: {executable}", exception);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(s_timeout);
        try
        {
            Task<string> output = process.StandardOutput.ReadToEndAsync(timeout.Token);
            Task<string> error = process.StandardError.ReadToEndAsync(timeout.Token);
            try
            {
                await process.StandardInput.WriteAsync(SolidCraftCommand.ToScript(commands).AsMemory(), timeout.Token).ConfigureAwait(false);
                process.StandardInput.Close();
            }
            catch (IOException)
            {
                // The process ended before it read the script; its exit code and error text say why.
            }

            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            string result = await output.ConfigureAwait(false);
            string message = await error.ConfigureAwait(false);
            if (process.ExitCode != 0)
            {
                throw new SolidCraftException($"SolidCraft reported an error: {message.Trim()}");
            }

            return Parse(result, commands.Count);
        }
        catch (OperationCanceledException exception)
        {
            process.Kill(entireProcessTree: true);
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            throw new SolidCraftException($"SolidCraft did not finish within {s_timeout.TotalSeconds:F0} s.", exception);
        }
    }

    private static JsonArray Parse(string result, int expected)
    {
        try
        {
            if (JsonNode.Parse(result) is JsonArray array && array.Count == expected)
            {
                return array;
            }
        }
        catch (System.Text.Json.JsonException exception)
        {
            throw new SolidCraftException("SolidCraft gave an answer that is not valid JSON.", exception);
        }

        throw new SolidCraftException("SolidCraft did not answer every command of the script.");
    }
}
