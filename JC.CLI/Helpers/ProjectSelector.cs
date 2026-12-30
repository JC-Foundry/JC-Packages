using System.Text.RegularExpressions;
using JC.CLI.Models;

namespace JC.CLI.Helpers;

public static partial class ProjectSelector
{
    // Matches project paths in both .sln and .slnx files
    [GeneratedRegex("\"(?<path>[^\"]+\\.csproj)\"", RegexOptions.IgnoreCase)]
    private static partial Regex ProjectPathPattern();

    /// <param name="root">The folder the tool runs in.</param>
    /// <param name="solution">A solution to use, or null to look for one.</param>
    /// <param name="project">A project to use, or null to look for one.</param>
    public static Selection Select(string root, string? solution = null, string? project = null)
    {
        var path = Path.GetFullPath(Path.Combine(root, solution ?? project ?? Find(root)));
        if (!File.Exists(path))
            throw new DocsException($"{solution ?? project} does not exist.");

        var isProject = Path.GetExtension(path).Equals(".csproj", StringComparison.OrdinalIgnoreCase);
        if (isProject ? solution is not null : project is not null)
            throw new DocsException($"{solution ?? project} is not a {(solution is null ? "C# project" : "solution")}.");

        var projects = isProject ? [path] : ReadSolution(path);
        return new Selection(Path.GetRelativePath(root, path).Replace('\\', '/'), projects);
    }

    private static string Find(string root)
    {
        var solutions = Directory.GetFiles(root)
            .Where(f => Path.GetExtension(f).ToLowerInvariant() is ".sln" or ".slnx")
            .ToList();
        if (solutions.Count > 1)
            throw new DocsException("This folder contains more than one solution. Choose one with --solution <path>.");
        if (solutions.Count == 1)
            return solutions[0];

        var projects = Directory.GetFiles(root, "*.csproj");
        return projects.Length == 1
            ? projects[0]
            : throw new DocsException(
                "Run this from a folder containing one solution or project, or choose one with --solution <path> or --project <path>.");
    }

    private static List<string> ReadSolution(string solution)
    {
        var folder = Path.GetDirectoryName(solution)!;
        var projects = ProjectPathPattern().Matches(File.ReadAllText(solution))
            .Select(m => Path.GetFullPath(Path.Combine(folder, m.Groups["path"].Value.Replace('\\', '/'))))
            .Distinct()
            .ToList();

        return projects.Count > 0
            ? projects
            : throw new DocsException($"{Path.GetFileName(solution)} contains no C# projects.");
    }
}
