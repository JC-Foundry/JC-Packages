using System.Text.RegularExpressions;
using JC.CLI.Helpers;
using JC.CLI.Models;
using NuGet.Versioning;

namespace JC.CLI.Services;

/// <summary>Decides which versions an update moves to. Changes nothing.</summary>
public partial class UpdatePlanner(PackageFeeds feeds)
{
    private const string ReleaseNotesUrl = "https://github.com/JC-Foundry/JC-Packages/blob/master/Documentation/Release-Notes/README.md";

    [GeneratedRegex(@"^(?<major>\d+)\.(?<minor>\d+)$")]
    private static partial Regex MajorMinorPattern();

    public static bool IsValidVersion(string version) =>
        MajorMinorPattern().IsMatch(version) || NuGetVersion.TryParseStrict(version, out _);

    public async Task<UpdatePlan> Plan(IReadOnlyList<VersionReference> references, UpdateRequest request)
    {
        var packages = references
            .GroupBy(r => r.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
        if (packages.Count == 0)
            throw new ToolException("No JC package references were found.");

        var selected = Select(packages, request);
        var available = (await Task.WhenAll(selected.Select(async id => (Id: id, Versions: await feeds.Versions(id)))))
            .ToDictionary(p => p.Id, p => p.Versions);

        var targets = Targets(packages, available, request);
        var neededBy = targets.Any(t => Changed(packages[t.Key], t.Value).Count > 0)
            ? await AddDependencies(packages, targets, request)
            : [];

        var changes = targets
            .Select(t => new PackageChange(t.Key, t.Value, Changed(packages[t.Key], t.Value), neededBy.GetValueOrDefault(t.Key)))
            .Where(c => c.References.Count > 0)
            .OrderBy(c => c.Id, StringComparer.OrdinalIgnoreCase)
            .ToList();

        CheckMajors(packages, targets, changes);
        return new UpdatePlan(changes, Notes(targets, available, changes, request));
    }

    private static List<string> Select(Dictionary<string, List<VersionReference>> packages, UpdateRequest request)
    {
        // CAP.SSO has its own numbers, so a suite version does not apply to it
        if (request.Packages.Count == 0)
            return packages.Keys.Where(id => request.Version is null || SuitePackages.IsInSuite(id)).ToList();

        foreach (var id in request.Packages.Where(id => !packages.ContainsKey(id)))
        {
            throw new ToolException(
                id.Equals(SuitePackages.ToolId, StringComparison.OrdinalIgnoreCase) ? $"Update this tool with 'dotnet tool update {SuitePackages.ToolId}'."
                : SuitePackages.IsUpdatable(id) ? $"No project references {id} directly. If another package brings it in, update that one."
                : $"{id} is not a JC package.");
        }

        return packages.Keys.Where(id => request.Packages.Contains(id, StringComparer.OrdinalIgnoreCase)).ToList();
    }

    private Dictionary<string, NuGetVersion> Targets(
        Dictionary<string, List<VersionReference>> packages,
        Dictionary<string, IReadOnlyCollection<NuGetVersion>> available,
        UpdateRequest request)
    {
        var unknown = available.Where(p => p.Value.Count == 0).Select(p => p.Key).ToList();
        if (unknown.Count > 0)
            throw new ToolException($"Not found in {feeds.Names}: {string.Join(", ", unknown)}. nuget.org is not used for JC packages.");

        var targets = new Dictionary<string, NuGetVersion>(StringComparer.OrdinalIgnoreCase);
        var missing = new List<string>();
        foreach (var (id, versions) in available)
        {
            var current = Current(packages[id]);
            var target = request.Version is null ? Latest(id, packages[id], versions, request.Level) : Specified(versions, request.Version);
            if (target is null)
                missing.Add($"  {id} (newest is {versions.Max()})");
            else
                // Never moves back unless a version was given
                targets[id] = request.Version is null && target < current ? current : target;
        }

        return missing.Count == 0
            ? targets
            : throw new ToolException($"{request.Version} is not available for:{Environment.NewLine}{string.Join(Environment.NewLine, missing)}");
    }

    private static NuGetVersion? Specified(IEnumerable<NuGetVersion> versions, string version)
    {
        var match = MajorMinorPattern().Match(version);
        if (!match.Success)
            return versions.FirstOrDefault(v => v == NuGetVersion.Parse(version));

        var (major, minor) = (int.Parse(match.Groups["major"].Value), int.Parse(match.Groups["minor"].Value));
        return versions.Where(v => !v.IsPrerelease && v.Major == major && v.Minor == minor).Max();
    }

    private static NuGetVersion Latest(
        string id, List<VersionReference> references, IEnumerable<NuGetVersion> versions, UpdateLevel level)
    {
        var current = Current(references);
        bool InRange(NuGetVersion v) =>
            level == UpdateLevel.Major || (v.Major == current.Major && (level == UpdateLevel.Minor || v.Minor == current.Minor));

        // Bringing these together would take one of them further than was asked
        if (references.Any(r => !InRange(r.Version!)))
            throw new ToolException(
                $"Projects reference different versions of {id}: {string.Join(", ", references.Select(r => r.Version).Distinct().Order())}. Choose one with --version.");

        return versions.Where(v => !v.IsPrerelease && InRange(v)).Max() ?? current;
    }

    /// <summary>Raises direct references that would otherwise be older than another package needs.</summary>
    /// <returns>The package needing each raised reference, by id.</returns>
    private async Task<Dictionary<string, string>> AddDependencies(
        Dictionary<string, List<VersionReference>> packages, Dictionary<string, NuGetVersion> targets, UpdateRequest request)
    {
        var neededBy = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var resolved = packages.Keys.ToDictionary(
            id => id, id => targets.TryGetValue(id, out var target) ? target : Current(packages[id]), StringComparer.OrdinalIgnoreCase);

        var queue = new Queue<string>(resolved.Keys);
        while (queue.TryDequeue(out var id))
        {
            var version = resolved[id];
            foreach (var dependency in await feeds.Dependencies(id, version))
            {
                if (dependency.VersionRange.MinVersion is not { } needed
                    || (resolved.TryGetValue(dependency.Id, out var have) && have >= needed))
                    continue;

                if (packages.ContainsKey(dependency.Id))
                {
                    if (request.Version is not null && targets.ContainsKey(dependency.Id) && !neededBy.ContainsKey(dependency.Id))
                        throw new ToolException($"{id} {version} needs {dependency.Id} {needed} or later, so it cannot be set to {have}.");

                    targets[dependency.Id] = needed;
                    neededBy[dependency.Id] = $"{id} {version}";
                }

                resolved[dependency.Id] = needed;
                queue.Enqueue(dependency.Id);
            }
        }

        return neededBy;
    }

    private static void CheckMajors(
        Dictionary<string, List<VersionReference>> packages, Dictionary<string, NuGetVersion> targets, List<PackageChange> changes)
    {
        if (!changes.Any(c => SuitePackages.IsInSuite(c.Id) && CrossesMajor(c)))
            return;

        var majors = packages.Keys.Where(SuitePackages.IsInSuite)
            .Select(id => (Id: id, Version: targets.GetValueOrDefault(id) ?? Current(packages[id])))
            .ToList();
        if (majors.Select(p => p.Version.Major).Distinct().Count() > 1)
            throw new ToolException(
                $"This would mix major versions, which are not compatible: {string.Join(", ", majors.Select(p => $"{p.Id} {p.Version}"))}. Update every package together.");
    }

    private static List<string> Notes(
        Dictionary<string, NuGetVersion> targets,
        Dictionary<string, IReadOnlyCollection<NuGetVersion>> available,
        List<PackageChange> changes,
        UpdateRequest request)
    {
        var newMajors = changes
            .Where(c => SuitePackages.IsInSuite(c.Id))
            .SelectMany(c => c.References.SelectMany(r => Enumerable.Range(r.Version!.Major + 1, Math.Max(0, c.To.Major - r.Version.Major))))
            .Distinct()
            .Order()
            .ToList();
        var notes = new List<string>();
        if (newMajors.Count > 0)
            notes.Add($"This moves to a new major version, with breaking changes. Follow the upgrade steps for {string.Join(", ", newMajors.Select(m => $"v{m}.0.0"))}: {ReleaseNotesUrl}");
        if (request.Version is not null)
            return notes;

        var suite = targets.Where(t => SuitePackages.IsInSuite(t.Key) && available.ContainsKey(t.Key)).ToList();
        if (suite.Count == 0)
            return notes;

        var reached = suite.Max(t => t.Value)!;
        var stable = suite.SelectMany(t => available[t.Key]).Where(v => !v.IsPrerelease).ToList();
        if (request.Level == UpdateLevel.Patch && stable.Where(v => v.Major == reached.Major && v.Minor > reached.Minor).Max() is { } minor)
            notes.Add($"{minor} is available. Leave out --patch to move to it.");
        if (request.Level != UpdateLevel.Major && stable.Where(v => v.Major > reached.Major).Max() is { } major)
            notes.Add($"{major} is available, with breaking changes. Use --major to move to it. Upgrade steps: {ReleaseNotesUrl}");
        return notes;
    }

    private static bool CrossesMajor(PackageChange change) => change.References.Any(r => r.Version!.Major != change.To.Major);

    private static List<VersionReference> Changed(List<VersionReference> references, NuGetVersion target) =>
        references.Where(r => r.Version != target).ToList();

    private static NuGetVersion Current(List<VersionReference> references)
    {
        var unreadable = references.FirstOrDefault(r => r.Version is null);
        return unreadable is null
            ? references.Max(r => r.Version)!
            : throw new ToolException(
                $"The version of {unreadable.Id} in {unreadable.File} is '{unreadable.RawVersion}'. This tool only changes plain versions, such as 8.2.2.");
    }
}
