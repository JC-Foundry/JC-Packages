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
    [GeneratedRegex(@"^\|\s*\[?v?\d+\.\d+\.\d+", RegexOptions.Multiline)]
    private static partial Regex ReleasePattern();

    /// <summary>The package with the newest notes, or null when none has any.</summary>
    public static RestoredPackage? Find(IReadOnlyList<RestoredPackage> packages) => packages
        .Where(p => p.ReleaseNotes.Any(n => n.OutputPath == IndexPath))
        // Every release adds a row, so the longest list is the newest. Package versions cannot be compared for this
        .OrderByDescending(CountReleases)
        .ThenByDescending(p => NuGetVersion.Parse(p.Version))
        .FirstOrDefault();

    private static int CountReleases(RestoredPackage package) =>
        ReleasePattern().Count(File.ReadAllText(package.ReleaseNotes.First(n => n.OutputPath == IndexPath).SourcePath));
}
