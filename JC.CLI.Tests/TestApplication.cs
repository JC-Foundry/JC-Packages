using System.Text.Json;
using JC.CLI.Services;

namespace JC.CLI.Tests;

/// <summary>A package for a test to restore. Files are the packaged files with their contents.</summary>
public record TestPackage(string Id, string Version, Dictionary<string, string> Files, bool IsDirect = false);

/// <summary>A temporary solution with hand-written restore data, so no restore is needed.</summary>
public sealed class TestApplication : IDisposable
{
    public string Root { get; } = Directory.CreateTempSubdirectory("jc-cli-tests-").FullName;
    public string Output => Path.Combine(Root, "docs", "pckg-docs");
    public string Cache => Path.Combine(Root, "cache");
    public string Console { get; private set; } = "";

    /// <summary>Runs a docs command and returns its exit code.</summary>
    public int Run(params string[] args)
    {
        using var writer = new StringWriter();
        var exitCode = new DocsCommand(Root, writer, writer).Run(["docs", .. args]);
        Console = writer.ToString();
        return exitCode;
    }

    public void Restore(params TestPackage[] packages) => RestoreProject("App", packages);

    public void RestoreProject(string project, params TestPackage[] packages) =>
        RestoreProject(project, ["net10.0"], packages.Select(p => (p, "net10.0")).ToArray());

    /// <summary>Restores a project whose target frameworks can resolve different packages.</summary>
    public void RestoreProject(string project, string[] frameworks, params (TestPackage Package, string Framework)[] packages)
    {
        var distinct = packages.Select(p => p.Package).DistinctBy(p => (p.Id, p.Version)).ToList();
        foreach (var package in distinct)
        {
            package.Files[$"{package.Id}.nuspec"] = $"""
                <package><metadata><id>{package.Id}</id><version>{package.Version}</version><authors>a</authors><description>d</description>
                <repository type="git" url="https://github.com/JC-Foundry/JC-Packages" commit="commit-{package.Version}" /></metadata></package>
                """;
            foreach (var (path, content) in package.Files)
                Write(Path.Combine(Cache, package.Id, package.Version, path), content);
        }

        var assets = new
        {
            version = 3,
            targets = frameworks.ToDictionary(f => f, f => packages.Where(p => p.Framework == f)
                .ToDictionary(p => $"{p.Package.Id}/{p.Package.Version}", _ => new { type = "package" })),
            libraries = distinct.ToDictionary(
                p => $"{p.Id}/{p.Version}",
                p => new { sha512 = "x", type = "package", path = $"{p.Id}/{p.Version}", files = p.Files.Keys }),
            packageFolders = new Dictionary<string, object> { [Cache] = new { } },
            project = new
            {
                frameworks = frameworks.ToDictionary(f => f, f => new
                {
                    dependencies = packages.Where(p => p.Framework == f && p.Package.IsDirect)
                        .ToDictionary(p => p.Package.Id, p => new { target = "Package", version = $"[{p.Package.Version}, )" })
                })
            }
        };
        Write(AssetsPath(project), JsonSerializer.Serialize(assets));
        Write(Path.Combine(Root, project, $"{project}.csproj"), "<Project />");

        var projects = Directory.GetFiles(Root, "*.csproj", SearchOption.AllDirectories).Order()
            .Select(p => $"""<Project Path="{Path.GetRelativePath(Root, p)}" />""");
        Write(Path.Combine(Root, "App.slnx"), $"<Solution>{string.Concat(projects)}</Solution>");
    }

    public string AssetsPath(string project = "App") => Path.Combine(Root, project, "obj", "project.assets.json");

    public string Read(string path) => File.ReadAllText(Path.Combine(Output, path));

    public bool Exists(string path) => Path.Exists(Path.Combine(Output, path));

    /// <summary>Writes a file in the generated folder.</summary>
    public void WriteOutput(string path, string content) => Write(Path.Combine(Output, path), content);

    /// <summary>Every generated file with its contents and write time.</summary>
    public Dictionary<string, (string, DateTime)> Snapshot() => Directory.GetFiles(Output, "*", SearchOption.AllDirectories)
        .ToDictionary(f => f, f => (File.ReadAllText(f), File.GetLastWriteTimeUtc(f)));

    private static void Write(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    public void Dispose() => Directory.Delete(Root, recursive: true);
}
