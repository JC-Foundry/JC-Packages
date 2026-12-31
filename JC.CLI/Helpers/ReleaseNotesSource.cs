using System.Text.RegularExpressions;
using JC.CLI.Models;
using NuGet.Versioning;

namespace JC.CLI.Helpers;

/// <summary>Chooses which package's copy of the suite's release notes to use.</summary>
public static partial class ReleaseNotesSource
{
    public const string OutputFolder = "Release-Notes";
    public const string IndexPath = $"{OutputFolder}/README.md";

    // A table row that starts with a version, linked or not
    [GeneratedRegex(@"^\|\s*\[?v?(?<version>\d+\.\d+\.\d+)", RegexOptions.Multiline)]
    private static partial Regex ReleasePattern();

    /// <summary>The package with the newest notes, or null when none has any.</summary>
    public static RestoredPackage? Find(IReadOnlyList<RestoredPackage> packages) => packages
        .Where(p => p.ReleaseNotes.Any(n => n.OutputPath == IndexPath))
        // A lower package version can be the later release, so compare the releases each copy lists
        .OrderByDescending(ReadReleases, Comparer<List<NuGetVersion>>.Create(Compare))
        .ThenByDescending(p => NuGetVersion.Parse(p.Version))
        .FirstOrDefault();

    /// <summary>The releases a package's notes list, newest version first.</summary>
    private static List<NuGetVersion> ReadReleases(RestoredPackage package) =>
        ReleasePattern().Matches(File.ReadAllText(package.ReleaseNotes.First(n => n.OutputPath == IndexPath).SourcePath))
            .Select(m => NuGetVersion.Parse(m.Groups["version"].Value))
            .OrderDescending()
            .ToList();

    // Decided at the first difference, so archiving old releases does not make a copy look older
    private static int Compare(List<NuGetVersion> left, List<NuGetVersion> right)
    {
        var difference = left.Zip(right, (l, r) => l.CompareTo(r)).FirstOrDefault(result => result != 0);
        return difference != 0 ? difference : left.Count.CompareTo(right.Count);
    }
}
