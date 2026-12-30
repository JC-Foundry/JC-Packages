using System.Collections.Concurrent;
using JC.CLI.Helpers;
using JC.CLI.Models;
using NuGet.Common;
using NuGet.Configuration;
using NuGet.Packaging.Core;
using NuGet.Protocol;
using NuGet.Protocol.Core.Types;
using NuGet.Versioning;

namespace JC.CLI.Services;

/// <summary>Looks up JC packages in the feeds NuGet is configured to use for a folder.</summary>
public sealed class PackageFeeds : IDisposable
{
    private const string PublicFeedHost = "nuget.org";

    private readonly List<PackageSource> _sources;
    private readonly PackageSourceMapping _mapping;
    private readonly SourceCacheContext _cache = new() { NoCache = true, RefreshMemoryCache = true };
    private readonly ConcurrentDictionary<string, Task<IReadOnlyDictionary<NuGetVersion, FindPackageByIdResource>>> _versions =
        new(StringComparer.OrdinalIgnoreCase);

    public PackageFeeds(string root)
    {
        try
        {
            var settings = Settings.LoadDefaultSettings(root);
            _mapping = PackageSourceMapping.GetPackageSourceMapping(settings);
            // JC packages are not published to nuget.org, so one found there would be somebody else's
            _sources = new PackageSourceProvider(settings).LoadPackageSources()
                .Where(s => s.IsEnabled && !IsPublicFeed(s))
                .ToList();
        }
        catch (NuGetConfigurationException ex)
        {
            throw new ToolException(ex.Message);
        }

        if (_sources.Count == 0)
            throw new ToolException("No feed for the JC packages is configured. nuget.org is not used for them.");
    }

    public string Names => string.Join(", ", _sources.Select(s => s.Name));

    public async Task<IReadOnlyCollection<NuGetVersion>> Versions(string id) => [.. (await Find(id)).Keys];

    /// <summary>The JC packages a version depends on. Empty when no feed has that version.</summary>
    public async Task<IReadOnlyList<PackageDependency>> Dependencies(string id, NuGetVersion version)
    {
        if (!(await Find(id)).TryGetValue(version, out var resource))
            return [];

        try
        {
            var info = await resource.GetDependencyInfoAsync(id, version, _cache, NullLogger.Instance, CancellationToken.None);
            return (info?.DependencyGroups ?? [])
                .SelectMany(g => g.Packages)
                .Where(d => SuitePackages.IsUpdatable(d.Id))
                .ToList();
        }
        catch (Exception ex) when (ex is NuGetProtocolException or HttpRequestException)
        {
            throw new ToolException($"{id} {version} could not be read from its feed: {ex.Message}");
        }
    }

    private Task<IReadOnlyDictionary<NuGetVersion, FindPackageByIdResource>> Find(string id) => _versions.GetOrAdd(id, Load);

    private async Task<IReadOnlyDictionary<NuGetVersion, FindPackageByIdResource>> Load(string id)
    {
        var allowed = _mapping.IsEnabled ? _mapping.GetConfiguredPackageSources(id) : null;
        var results = await Task.WhenAll(_sources
            .Where(s => allowed is null || allowed.Contains(s.Name, StringComparer.OrdinalIgnoreCase))
            .Select(s => Load(id, s)));

        return results.SelectMany(r => r)
            .DistinctBy(r => r.Version)
            .ToDictionary(r => r.Version, r => r.Resource);
    }

    private async Task<IEnumerable<(NuGetVersion Version, FindPackageByIdResource Resource)>> Load(string id, PackageSource source)
    {
        try
        {
            var resource = await Repository.Factory.GetCoreV3(source).GetResourceAsync<FindPackageByIdResource>()
                ?? throw new ToolException($"'{source.Name}' is not a NuGet feed.");
            var versions = await resource.GetAllVersionsAsync(id, _cache, NullLogger.Instance, CancellationToken.None);
            return (versions ?? []).Select(v => (v, resource)).ToList();
        }
        catch (Exception ex) when (ex is NuGetProtocolException or HttpRequestException)
        {
            // Carrying on could settle for an older version than the newest
            throw new ToolException($"The feed '{source.Name}' could not be read: {(ex.InnerException ?? ex).Message}");
        }
    }

    private static bool IsPublicFeed(PackageSource source) =>
        source.IsHttp
        && source.SourceUri is { } uri
        && (uri.Host.Equals(PublicFeedHost, StringComparison.OrdinalIgnoreCase)
            || uri.Host.EndsWith($".{PublicFeedHost}", StringComparison.OrdinalIgnoreCase));

    public void Dispose() => _cache.Dispose();
}
