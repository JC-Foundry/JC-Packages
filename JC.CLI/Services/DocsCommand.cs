using JC.CLI.Helpers;
using JC.CLI.Models;

namespace JC.CLI.Services;

/// <summary>Parses the command line, runs a docs command and reports the result.</summary>
public class DocsCommand(string root, TextWriter output, TextWriter error)
{
    public const int Success = 0;
    public const int Failure = 1;
    public const int SyncNeeded = 2;

    private const string Usage = $"""
        Usage: dotnet jc docs <command> [options]

        Keeps the guides for the restored JC packages in {DocsFolder.RelativePath}.
        Run it from the folder containing the solution, after 'dotnet restore'.

        Commands:
          status             Show what has changed, without writing anything
          sync               Bring the guides up to date
          clean              Remove the generated files

        Options:
          --solution <path>  The solution to use (status, sync)
          --project <path>   The project to use (status, sync)
          --force            Rewrite every file, even if it is current (sync)

        Exit codes: 0 up to date or done, 1 failed, 2 sync needed (status)
        """;

    public int Run(string[] args)
    {
        if (args.Any(a => a is "--help" or "-h"))
        {
            output.WriteLine(Usage);
            return Success;
        }

        if (!TryParse(args, out var command, out var solution, out var project, out var force))
        {
            error.WriteLine(Usage);
            return Failure;
        }

        try
        {
            var service = new DocsService(root);
            return command switch
            {
                "status" => Status(service, ProjectSelector.Select(root, solution, project)),
                "sync" => Sync(service, ProjectSelector.Select(root, solution, project), force),
                _ => Clean(service)
            };
        }
        catch (Exception ex) when (ex is DocsException or IOException or UnauthorizedAccessException)
        {
            error.WriteLine(ex.Message);
            return Failure;
        }
    }

    private static bool TryParse(string[] args, out string command, out string? solution, out string? project, out bool force)
    {
        (command, solution, project, force) = ("", null, null, false);
        if (args is not ["docs", "status" or "sync" or "clean", ..])
            return false;

        command = args[1];
        for (var i = 2; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--force" when command == "sync":
                    force = true;
                    break;
                case "--solution" when command != "clean" && project is null && i + 1 < args.Length:
                    solution = args[++i];
                    break;
                case "--project" when command != "clean" && solution is null && i + 1 < args.Length:
                    project = args[++i];
                    break;
                default:
                    return false;
            }
        }

        return true;
    }

    private int Status(DocsService service, Selection selection)
    {
        var report = service.Status(selection);
        WritePackages(report);
        foreach (var file in report.Files.Where(f => f.State != FileState.Current))
            output.WriteLine($"  {file.State,-8} {file.Path}");

        output.WriteLine(report.IsCurrent
            ? "Up to date with the last restore."
            : "Not up to date with the last restore. Run 'dotnet jc docs sync'.");
        return report.IsCurrent ? Success : SyncNeeded;
    }

    private int Sync(DocsService service, Selection selection, bool force)
    {
        var result = service.Sync(selection, force);
        WritePackages(result.Report);
        output.WriteLine($"{result.Written} written, {result.Removed} removed, from the last restore. Index: {DocsFolder.RelativePath}/{IndexRenderer.FileName}");
        return Success;
    }

    private int Clean(DocsService service)
    {
        var removed = service.Clean();
        output.WriteLine(removed is null ? "Nothing to clean." : $"{removed} removed.");
        return Success;
    }

    private void WritePackages(DocsReport report)
    {
        foreach (var package in report.Packages)
            output.WriteLine($"{package.Id} {Version(package, report)}: {Guides(package, report.Packages)}");

        var ids = report.Packages.Select(p => p.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var package in (report.PreviousPackages ?? []).Where(p => !ids.Contains(p.Id)))
            output.WriteLine($"{package.Id} {package.Version}: no longer used");
    }

    private static string Version(RestoredPackage package, DocsReport report)
    {
        var previous = (report.PreviousPackages ?? [])
            .Where(p => p.Id.Equals(package.Id, StringComparison.OrdinalIgnoreCase))
            .Select(p => p.Version)
            .ToList();
        return previous.Count == 0 || previous.Contains(package.Version)
            ? package.Version
            : $"{string.Join(", ", previous)} -> {package.Version}";
    }

    private static string Guides(RestoredPackage package, IReadOnlyList<RestoredPackage> packages)
    {
        if (package.Guides.Count > 0)
            return package.Guides.Count == 1 ? "1 guide" : $"{package.Guides.Count} guides";

        var parents = GuideResolver.ParentGuides(package, packages).Select(p => $"{p.Parent.Id} {p.Parent.Version}").ToList();
        return parents.Count > 0 ? $"see {string.Join(", ", parents)}" : "no guides in this version";
    }
}
