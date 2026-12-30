using JC.CLI.Helpers;
using JC.CLI.Models;
using NuGet.Versioning;

namespace JC.CLI.Services;

/// <summary>Parses the command line, runs an update and reports the result.</summary>
public class UpdateCommand(string root, TextWriter output, TextWriter error)
{
    private const string Usage = """
        Usage: dotnet jc update [packages] [options]

        Updates JC package references, then restores and brings the guides up to date.
        Without package names, it updates every JC package. Without a version option, it
        moves to the newest version within the current major.

        Options:
          -p, --patch          Only move to the newest patch of the current minor
          -mj, --major         Move to the newest version, even in a new major
          --version <version>  Move to this version, such as 8.2.2, or to each package's
                               newest patch of a minor, such as 8.2
          --dry-run            Show the changes without making them
          --no-restore         Change the project files only
          --solution <path>    The solution to use
          --project <path>     The project to use

        Exit codes: 0 done or nothing to do, 1 failed
        """;

    private record Options(UpdateRequest Request, string? Solution, string? Project, bool DryRun, bool NoRestore);

    public async Task<int> Run(string[] args)
    {
        if (args.Any(a => a is "--help" or "-h"))
        {
            output.WriteLine(Usage);
            return DocsCommand.Success;
        }

        if (Parse(args) is not { } options)
        {
            error.WriteLine(Usage);
            return DocsCommand.Failure;
        }

        try
        {
            await Update(options);
            return DocsCommand.Success;
        }
        catch (Exception ex) when (ex is ToolException or IOException or UnauthorizedAccessException)
        {
            error.WriteLine(ex.Message);
            return DocsCommand.Failure;
        }
    }

    private static Options? Parse(string[] args)
    {
        if (args is not ["update", ..])
            return null;

        var packages = new List<string>();
        var levels = new List<UpdateLevel>();
        string? version = null, solution = null, project = null;
        bool dryRun = false, noRestore = false;

        for (var i = 1; i < args.Length; i++)
        {
            var hasValue = i + 1 < args.Length && !args[i + 1].StartsWith('-');
            switch (args[i])
            {
                case "--patch" or "-p":
                    levels.Add(UpdateLevel.Patch);
                    break;
                case "--major" or "-mj":
                    levels.Add(UpdateLevel.Major);
                    break;
                case "--version" when hasValue && version is null && UpdatePlanner.IsValidVersion(args[i + 1]):
                    version = args[++i];
                    break;
                case "--solution" when hasValue && solution is null && project is null:
                    solution = args[++i];
                    break;
                case "--project" when hasValue && project is null && solution is null:
                    project = args[++i];
                    break;
                case "--dry-run":
                    dryRun = true;
                    break;
                case "--no-restore":
                    noRestore = true;
                    break;
                case var package when !package.StartsWith('-'):
                    packages.Add(package);
                    break;
                default:
                    return null;
            }
        }

        // Only one of --patch, --major and --version makes sense
        return levels.Count + (version is null ? 0 : 1) > 1
            ? null
            : new Options(new UpdateRequest(packages, levels.FirstOrDefault(), version), solution, project, dryRun, noRestore);
    }

    private async Task Update(Options options)
    {
        var selection = ProjectSelector.Select(root, options.Solution, options.Project);
        using var feeds = new PackageFeeds(root);
        var plan = await new UpdatePlanner(feeds).Plan(VersionReferences.Read(selection), options.Request);

        foreach (var change in plan.Changes)
            output.WriteLine(Describe(change));
        await Finish(options, selection, plan);

        foreach (var note in plan.Notes)
            output.WriteLine(note);
        await ReportNewerTool(feeds);
    }

    private async Task Finish(Options options, Selection selection, UpdatePlan plan)
    {
        if (plan.Changes.Count == 0)
        {
            output.WriteLine("Nothing to update.");
            return;
        }

        if (options.DryRun)
        {
            output.WriteLine("Dry run: nothing was changed.");
            return;
        }

        if (options.NoRestore)
        {
            UpdateService.Apply(plan);
            output.WriteLine("Project files updated. Run 'dotnet restore' next, then 'dotnet jc docs sync' if you use the guides.");
            return;
        }

        output.WriteLine("Restoring...");
        await new UpdateService(root).ApplyAndRestore(plan, selection);
        output.WriteLine("Updated and restored.");
        SyncGuides(selection);
    }

    private void SyncGuides(Selection selection)
    {
        if (!new DocsFolder(root).IsGenerated)
            return;

        try
        {
            var result = new DocsService(root).Sync(selection);
            output.WriteLine($"Guides synced: {result.Written} written, {result.Removed} removed.");
        }
        catch (ToolException ex)
        {
            throw new ToolException($"The packages are updated, but the guides are not. {ex.Message}");
        }
    }

    private async Task ReportNewerTool(PackageFeeds feeds)
    {
        var current = new NuGetVersion(typeof(UpdateCommand).Assembly.GetName().Version!);
        var newest = (await feeds.Versions(SuitePackages.ToolId)).Where(v => !v.IsPrerelease).Max();
        if (newest > current)
            output.WriteLine($"{SuitePackages.ToolId} {newest} is available. Run 'dotnet tool update {SuitePackages.ToolId}'.");
    }

    private static string Describe(PackageChange change)
    {
        var from = string.Join(", ", change.References.Select(r => r.Version).Distinct().Order());
        return $"{change.Id} {from} -> {change.To}{(change.NeededBy is null ? "" : $" (needed by {change.NeededBy})")}";
    }
}
