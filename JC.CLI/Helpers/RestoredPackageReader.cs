using JC.CLI.Models;
using NuGet.Common;
using NuGet.Packaging;
using NuGet.ProjectModel;

namespace JC.CLI.Helpers;

/// <summary>Finds the JC packages an application restored. Never restores or contacts a feed.</summary>
public static class RestoredPackageReader
{
    private const string RepositoryUrl = "https://github.com/JC-Foundry/JC-Packages";
    private const string PackagedGuidesFolder = "docs/";
    private const string RepositoryGuidesFolder = "Documentation/";
    private const string ReadmeFile = "README.md";
    private const string PackagedReleaseNotesFolder = "release-notes/";
    private const string RepositoryReleaseNotesFolder = "Documentation/Release-Notes/";

    public static IReadOnlyList<RestoredPackage> Read(Selection selection)
    {
        var packages = selection.Projects
            .SelectMany(ReadProject)
            .GroupBy(p => (Id: p.Id.ToLowerInvariant(), p.Version))
            .Select(g => g.First() with { Uses = g.SelectMany(p => p.Uses).Distinct().ToList() })
            .GroupBy(p => p.Id, StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase);

        // A version folder is only needed when there is more than one version
        return packages
            .SelectMany(g => g.Count() == 1 ? g : g.OrderBy(p => p.Version, StringComparer.Ordinal).Select(AddVersionFolder))
            .ToList();
    }

    private static RestoredPackage AddVersionFolder(RestoredPackage package) => package with
    {
        Guides = package.Guides
            .Select(g => g with { OutputPath = $"{package.Id}/{package.Version}/{g.OutputPath[(package.Id.Length + 1)..]}" })
            .ToList()
    };

    private static IEnumerable<RestoredPackage> ReadProject(string project)
    {
        var name = Path.GetFileNameWithoutExtension(project);
        var assets = ReadAssets(project, name);

        foreach (var library in assets.Libraries.Where(l => l.Type == "package"))
        {
            var folder = assets.PackageFolders
                .Select(f => Path.Combine(f.Path, library.Path))
                .FirstOrDefault(Directory.Exists);

            if (folder is null)
            {
                // The id is all there is to go on, and only a JC package matters
                if (library.Name.StartsWith("JC.", StringComparison.OrdinalIgnoreCase) || GuideSources.ReadmePackages.Contains(library.Name))
                    throw new DocsException(
                        $"{library.Name} {library.Version} is missing from the NuGet package folder. Run 'dotnet restore' first.");
                continue;
            }

            var uses = assets.Targets
                .Where(t => t.Libraries.Any(l => l.Name == library.Name && l.Version == library.Version))
                .Select(t => new PackageUse(name, t.TargetFramework.GetShortFolderName(), IsDirect(assets, t, library.Name)))
                .Distinct()
                .ToList();

            var package = ReadPackage(folder, library.Name, library.Version.ToNormalizedString(), uses, library.Files);
            if (package is not null)
                yield return package;
        }
    }

    private static LockFile ReadAssets(string project, string name)
    {
        var path = Path.Combine(Path.GetDirectoryName(project)!, "obj", LockFileFormat.AssetsFileName);
        if (!File.Exists(path))
            throw new DocsException($"{name} has not been restored. Run 'dotnet restore' first.");

        // NuGet reports unreadable data as a negative version
        var assets = LockFileUtilities.GetLockFile(path, NullLogger.Instance);
        if (assets is null || assets.Version < 0 || assets.PackageSpec is null)
            throw new DocsException($"The restore data for {name} could not be read. Run 'dotnet restore' again.");
        if (assets.LogMessages.Any(m => m.Level == LogLevel.Error))
            throw new DocsException($"The last restore of {name} failed. Fix it and run 'dotnet restore' again.");

        return assets;
    }

    private static bool IsDirect(LockFile assets, LockFileTarget target, string id) => assets.PackageSpec.TargetFrameworks
        .Where(f => f.FrameworkName == target.TargetFramework)
        .SelectMany(f => f.Dependencies)
        .Any(d => d.Name.Equals(id, StringComparison.OrdinalIgnoreCase));

    /// <summary>Reads an extracted package. Null when it is not a JC package.</summary>
    public static RestoredPackage? ReadPackage(
        string folder, string id, string version, IReadOnlyList<PackageUse> uses, IEnumerable<string> packageFiles)
    {
        var files = packageFiles.ToList();
        var nuspec = files.FirstOrDefault(f => f.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase));
        if (nuspec is null)
            return null;

        var repository = new NuspecReader(Path.Combine(folder, nuspec)).GetRepositoryMetadata();
        if (!string.Equals(repository?.Url, RepositoryUrl, StringComparison.OrdinalIgnoreCase))
            return null;

        var guides = files
            .Where(f => f.StartsWith(PackagedGuidesFolder, StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .Select(f => ToGuide(id, folder, f))
            .ToList();
        if (guides.Count == 0 && GuideSources.ReadmePackages.Contains(id) && files.Contains(ReadmeFile))
            guides.Add(new Guide(Path.Combine(folder, ReadmeFile), $"{id}/{ReadmeFile}", $"{id}/{ReadmeFile}"));

        return new RestoredPackage(
            id,
            version,
            uses,
            RepositoryUrl,
            string.IsNullOrWhiteSpace(repository!.Commit) ? null : repository.Commit,
            guides,
            files.Where(f => f.StartsWith(PackagedReleaseNotesFolder, StringComparison.Ordinal))
                .Order(StringComparer.Ordinal)
                .Select(f => ToReleaseNote(id, folder, f))
                .ToList());
    }

    private static Guide ToGuide(string packageId, string packageFolder, string file)
    {
        // docs/<folder>/<guide>: the folder is the one under Documentation/
        var segments = file.Split('/');
        if (segments.Length < 3 || segments.Contains(".."))
            throw new DocsException($"{packageId} contains a guide at an unexpected path: {file}");

        return new Guide(
            Path.Combine(packageFolder, file),
            RepositoryGuidesFolder + file[PackagedGuidesFolder.Length..],
            $"{packageId}/{string.Join('/', segments.Skip(2))}");
    }

    private static Guide ToReleaseNote(string packageId, string packageFolder, string file)
    {
        if (file.Split('/').Contains(".."))
            throw new DocsException($"{packageId} contains a release note at an unexpected path: {file}");

        var path = file[PackagedReleaseNotesFolder.Length..];
        return new Guide(Path.Combine(packageFolder, file), RepositoryReleaseNotesFolder + path, $"{ReleaseNotesSource.OutputFolder}/{path}");
    }
}
