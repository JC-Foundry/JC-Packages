using JC.CLI.Models;

namespace JC.CLI.Helpers;

/// <summary>Chooses between versions of a guide when projects resolve different ones.</summary>
public static class GuideResolver
{
    /// <summary>
    /// The output path for each repository path that a package's guides can link to. The index stands in for a
    /// guide whose version is ambiguous.
    /// </summary>
    public static IReadOnlyDictionary<string, string> OutputPaths(RestoredPackage from, IReadOnlyList<RestoredPackage> packages)
    {
        var paths = new Dictionary<string, string>();
        foreach (var versions in packages.GroupBy(p => p.Id, StringComparer.OrdinalIgnoreCase))
        {
            var candidates = versions.Key.Equals(from.Id, StringComparison.OrdinalIgnoreCase)
                ? [from]
                : versions.Where(v => UsedTogether(from, v)).ToList();

            if (candidates.Count == 0)
            {
                // Never used together. With several versions of the linking package, a local copy may not match it
                if (packages.Count(p => p.Id.Equals(from.Id, StringComparison.OrdinalIgnoreCase)) > 1)
                    continue;
                candidates = versions.ToList();
            }

            foreach (var guide in candidates.SelectMany(c => c.Guides))
                paths[guide.RepositoryPath] = candidates.Count == 1 ? guide.OutputPath : IndexRenderer.FileName;
        }

        // Only release notes link to release notes, so these always come from the same package
        foreach (var note in from.ReleaseNotes)
            paths[note.RepositoryPath] = note.OutputPath;

        return paths;
    }

    /// <summary>The packages documenting one that ships no guides, with the guides that apply to it.</summary>
    public static IEnumerable<(RestoredPackage Parent, IReadOnlyList<Guide> Guides)> ParentGuides(
        RestoredPackage package, IReadOnlyList<RestoredPackage> packages)
    {
        if (!GuideSources.Parents.TryGetValue(package.Id, out var source))
            yield break;

        foreach (var parent in packages.Where(p => p.Id.Equals(source.Parent, StringComparison.OrdinalIgnoreCase) && UsedTogether(package, p)))
        {
            var guides = parent.Guides.Where(g => source.File is null || Path.GetFileName(g.OutputPath) == source.File).ToList();
            if (guides.Count > 0)
                yield return (parent, guides);
        }
    }

    private static bool UsedTogether(RestoredPackage first, RestoredPackage second) =>
        first.Uses.Any(a => second.Uses.Any(b => a.Project == b.Project && a.Framework == b.Framework));
}
