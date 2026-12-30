using System.Diagnostics;
using JC.CLI.Helpers;
using JC.CLI.Models;

namespace JC.CLI.Services;

/// <summary>Writes an update to the project files and restores, undoing it if the restore fails.</summary>
public class UpdateService(string root)
{
    public static void Apply(UpdatePlan plan) => Write(Contents(plan));

    /// <summary>Applies an update and restores. Throws, with the files put back, when the restore fails.</summary>
    public async Task ApplyAndRestore(UpdatePlan plan, Selection selection)
    {
        var contents = Contents(plan);
        var originals = contents.Keys.ToDictionary(file => file, File.ReadAllBytes);

        // Ctrl+C also stops the restore, so staying alive is enough to undo the update
        ConsoleCancelEventHandler keepRunning = (_, e) => e.Cancel = true;
        Console.CancelKeyPress += keepRunning;
        try
        {
            Write(contents);
            var (succeeded, output) = await Restore(selection);
            if (succeeded)
                return;

            Write(originals);
            var recovered = (await Restore(selection)).Succeeded;
            throw new ToolException(
                $"{output.Trim()}{Environment.NewLine}{Environment.NewLine}The restore failed, so the project files have been put back."
                + (recovered ? "" : " Restoring them failed too. Run 'dotnet restore' to see why."));
        }
        catch (Exception ex) when (ex is not ToolException)
        {
            Write(originals);
            throw;
        }
        finally
        {
            Console.CancelKeyPress -= keepRunning;
        }
    }

    private static Dictionary<string, byte[]> Contents(UpdatePlan plan) => plan.Changes
        .SelectMany(c => c.References.Select(r => (Reference: r, Version: c.To)))
        .GroupBy(c => c.Reference.File)
        .ToDictionary(g => g.Key, g => VersionReferences.Change(g.Key, g));

    private static void Write(Dictionary<string, byte[]> contents)
    {
        foreach (var (file, content) in contents)
            File.WriteAllBytes(file, content);
    }

    private async Task<(bool Succeeded, string Output)> Restore(Selection selection)
    {
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            WorkingDirectory = root,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var argument in new[] { "restore", Path.GetFullPath(Path.Combine(root, selection.Name)), "--verbosity", "quiet" })
            start.ArgumentList.Add(argument);

        using var process = Process.Start(start) ?? throw new ToolException("dotnet could not be started.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode == 0, await output + await error);
    }
}
