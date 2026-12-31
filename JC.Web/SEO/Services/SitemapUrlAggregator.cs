using JC.Web.SEO.Helpers;
using JC.Web.SEO.Models;
using JC.Web.SEO.Models.Options;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.RazorPages.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;

namespace JC.Web.SEO.Services;

/// <summary>
/// Collects sitemap URLs from all three sources — discovered routes, registered providers, and
/// explicitly configured entries — then de-duplicates and orders them.
/// </summary>
/// <remarks>
/// <para>
/// Every path into the sitemap runs through <see cref="GetAllAsync"/>, so this is the single place
/// a cache would be introduced if provider cost ever becomes a problem.
/// </para>
/// <para>
/// Ordering is deliberately deterministic. When the sitemap is split into numbered files, the
/// contents of <c>/sitemap-2.xml</c> are decided by position in this list — if the order varied
/// between requests, a crawler fetching the index and then each file would see URLs shift
/// between them and miss some entirely.
/// </para>
/// </remarks>
internal sealed class SitemapUrlAggregator(
    EndpointDataSource endpointDataSource,
    IEnumerable<ISitemapUrlProvider> providers,
    SitemapStartTime startTime,
    ILogger<SitemapUrlAggregator> logger,
    PageLoader? pageLoader = null)
{
    /// <summary>
    /// Builds the complete, ordered, de-duplicated URL list for the sitemap.
    /// </summary>
    /// <param name="options">The options for the request's host.</param>
    /// <param name="request">The request, whose host decides which routes are listed.</param>
    /// <param name="cancellationToken">Cancellation token for the request.</param>
    /// <returns>All sitemap URLs, ordered deterministically.</returns>
    public async Task<IReadOnlyList<SitemapUrl>> GetAllAsync(
        SitemapOptions options, HttpRequest request, CancellationToken cancellationToken = default)
    {
        var collected = new List<SitemapUrl>();

        if (options.DiscoverRoutes)
            collected.AddRange(await DiscoverRoutesAsync(options, request));

        collected.AddRange(options.Urls);

        foreach (var provider in providers)
        {
            var urls = await provider.GetUrlsAsync(cancellationToken);
            collected.AddRange(urls);
        }

        // Later entries win, so a provider or explicit entry can supply a real lastmod for a
        // path discovery already found with only the start-up timestamp.
        var deduplicated = new Dictionary<string, SitemapUrl>(StringComparer.OrdinalIgnoreCase);
        foreach (var url in collected.Where(u => !string.IsNullOrWhiteSpace(u.Location)))
        {
            // Skipped rather than thrown, so one bad entry cannot take down the whole sitemap.
            if (!SeoUrlResolver.IsSupported(url.Location))
            {
                logger.LogWarning("Sitemap entry {Location} is not a web URL or site-relative path and was skipped.", url.Location);
                continue;
            }

            deduplicated[url.Location] = url;
        }

        return deduplicated.Values
            .OrderBy(u => u.Location, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Finds indexable routes from the application's endpoints, skipping anything parameterised,
    /// excluded by prefix, marked with <see cref="SitemapIgnoreAttribute"/>, or not reachable by GET.
    /// </summary>
    private async Task<IEnumerable<SitemapUrl>> DiscoverRoutesAsync(SitemapOptions options, HttpRequest request)
    {
        var candidates = endpointDataSource.Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => IsDiscoverableEndpoint(e, options))
            .Where(IsGettable)
            .Where(e => IsServedOnHost(e, request))
            .Where(e => IsIndexablePath(e.RoutePattern.RawText, options));

        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var endpoint in candidates)
        {
            if (!await IsIgnoredAsync(endpoint))
                paths.Add(NormalisePath(endpoint.RoutePattern.RawText!));
        }

        return paths.Select(path => new SitemapUrl(path) { LastModified = startTime.StartedUtc });
    }

    private async Task<bool> IsIgnoredAsync(RouteEndpoint endpoint)
    {
        if (endpoint.Metadata.GetMetadata<SitemapIgnoreAttribute>() is not null)
            return true;

        if (pageLoader is null || endpoint.Metadata.GetMetadata<PageActionDescriptor>() is not { } page)
            return false;

        // A page's own attributes only become available once it is loaded. Routing shares the cached
        // result, so this must pass the same metadata as routing does.
        var loaded = await pageLoader.LoadAsync(page, endpoint.Metadata);
        return HasIgnoreAttribute(loaded.ModelTypeInfo) || HasIgnoreAttribute(loaded.PageTypeInfo);
    }

    private static bool HasIgnoreAttribute(Type? type)
        => type?.IsDefined(typeof(SitemapIgnoreAttribute), inherit: false) == true;

    private static bool IsDiscoverableEndpoint(RouteEndpoint endpoint, SitemapOptions options)
    {
        if (endpoint.Metadata.GetMetadata<PageActionDescriptor>() is not null)
            return true;

        return options.DiscoverControllers
               && endpoint.Metadata.GetMetadata<ControllerActionDescriptor>() is not null;
    }

    /// <summary>
    /// An endpoint with no declared methods is reachable by any verb, so absence of the metadata
    /// counts as GET.
    /// </summary>
    private static bool IsGettable(RouteEndpoint endpoint)
    {
        var methods = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>();
        return methods is null || methods.HttpMethods.Contains("GET", StringComparer.OrdinalIgnoreCase);
    }

    // A route tied to another host would only be a 404 here.
    private static bool IsServedOnHost(RouteEndpoint endpoint, HttpRequest request)
    {
        var hosts = endpoint.Metadata.GetMetadata<IHostMetadata>()?.Hosts;
        return hosts is null || hosts.Count == 0 || hosts.Any(host => HostPattern.Matches(host, request));
    }

    private static bool IsIndexablePath(string? path, SitemapOptions options)
    {
        // An empty route is the home page, such as @page "/".
        if (path is null)
            return false;

        // A parameterised route cannot be resolved to a real URL here — those belong to a provider.
        if (path.Contains('{'))
            return false;

        var rooted = path.StartsWith('/') ? path : "/" + path;
        return !options.ExcludePrefixes.Any(prefix =>
            rooted.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Collapses the Razor Pages convention where <c>/Index</c> and its parent directory address the
    /// same page. Emitting both would hand crawlers two URLs for identical content.
    /// </summary>
    internal static string NormalisePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return "/";

        if (!path.StartsWith('/'))
            path = "/" + path;

        if (path.Equals("/Index", StringComparison.OrdinalIgnoreCase))
            return "/";

        if (path.EndsWith("/Index", StringComparison.OrdinalIgnoreCase))
            return path[..^"/Index".Length];

        return path;
    }
}
