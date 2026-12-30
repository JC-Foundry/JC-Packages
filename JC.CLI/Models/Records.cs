using System.Text.Json.Serialization;

namespace JC.CLI.Models;

/// <summary>The solution or project whose packages are documented.</summary>
/// <param name="Name">Path relative to the folder the tool runs in.</param>
/// <param name="Projects">Full paths of the projects it covers.</param>
public record Selection(string Name, IReadOnlyList<string> Projects);

/// <summary>One version of a JC package resolved by the application's last restore.</summary>
public record RestoredPackage(
    string Id,
    string Version,
    IReadOnlyList<PackageUse> Uses,
    string RepositoryUrl,
    string? Commit,
    IReadOnlyList<Guide> Guides,
    IReadOnlyList<Guide> ReleaseNotes)
{
    public bool IsDirect => Uses.Any(u => u.IsDirect);
}

/// <summary>A project and target framework that resolves a package.</summary>
public record PackageUse(string Project, string Framework, bool IsDirect);

/// <summary>A guide inside a restored package.</summary>
/// <param name="SourcePath">Full path in the NuGet package folder.</param>
/// <param name="RepositoryPath">Path in the JC-Packages repository, used to resolve links.</param>
/// <param name="OutputPath">Path relative to the generated folder.</param>
public record Guide(string SourcePath, string RepositoryPath, string OutputPath);

/// <summary>Records which files the tool owns.</summary>
[method: JsonConstructor]
public record Manifest(
    int SchemaVersion,
    string Generator,
    string Selection,
    IReadOnlyList<ManifestPackage> Packages,
    IReadOnlyList<ManifestFile> Files)
{
    public const int CurrentSchemaVersion = 1;
    public const string CurrentGenerator = "JC.CLI";

    public Manifest(string selection, IReadOnlyList<ManifestPackage> packages, IReadOnlyList<ManifestFile> files)
        : this(CurrentSchemaVersion, CurrentGenerator, selection, packages, files)
    {
    }
}

public record ManifestPackage(string Id, string Version, IReadOnlyList<PackageUse> UsedBy);

/// <param name="Path">Path relative to the generated folder.</param>
/// <param name="Sha256">Hash of the generated file, after links are rewritten.</param>
public record ManifestFile(string Path, string Sha256);

public record FileStatus(string Path, FileState State);

/// <param name="Packages">The packages in the last restore.</param>
/// <param name="PreviousPackages">The packages at the last sync. Null when there has not been one.</param>
/// <param name="Files">Each file as it was before any change.</param>
public record DocsReport(
    IReadOnlyList<RestoredPackage> Packages,
    IReadOnlyList<ManifestPackage>? PreviousPackages,
    IReadOnlyList<FileStatus> Files)
{
    public bool IsCurrent => Files.All(f => f.State == FileState.Current);
}

/// <param name="Report">The state before the sync.</param>
/// <param name="Written">Number of files written, not counting the manifest.</param>
/// <param name="Removed">Number of files removed.</param>
public record SyncResult(DocsReport Report, int Written, int Removed);
