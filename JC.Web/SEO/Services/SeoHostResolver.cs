using JC.Web.SEO.Helpers;
using JC.Web.SEO.Models;
using JC.Web.SEO.Models.Options;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace JC.Web.SEO.Services;

/// <summary>
/// Finds the settings registered with <c>AddSeoHost</c> for a request's host.
/// </summary>
internal sealed class SeoHostResolver(
    IEnumerable<SeoHostRegistration> registrations,
    IOptionsFactory<SitemapOptions> sitemapFactory,
    IOptionsFactory<RobotsOptions> robotsFactory,
    IOptionsFactory<SeoMetaOptions> metaFactory)
{
    // Most specific first: exact hosts before wildcards, then with a port, then the longest.
    private readonly List<SeoHostSettings> _hosts = registrations
        .OrderBy(r => HostPattern.IsWildcard(r.Host))
        .ThenByDescending(r => new HostString(r.Host).Port.HasValue)
        .ThenByDescending(r => r.Host.Length)
        .Select(r => Build(r, sitemapFactory, robotsFactory, metaFactory))
        .ToList();

    /// <summary>The settings for the request's host, or null when the shared ones apply.</summary>
    public SeoHostSettings? Find(HttpRequest request)
        => _hosts.FirstOrDefault(h => HostPattern.Matches(h.Host, request));

    private static SeoHostSettings Build(
        SeoHostRegistration registration,
        IOptionsFactory<SitemapOptions> sitemapFactory,
        IOptionsFactory<RobotsOptions> robotsFactory,
        IOptionsFactory<SeoMetaOptions> metaFactory)
    {
        // The factory returns a new instance each time, so one host's changes never reach another.
        var sitemap = sitemapFactory.Create(Options.DefaultName);
        var robots = robotsFactory.Create(Options.DefaultName);
        var meta = metaFactory.Create(Options.DefaultName);

        if (registration.BaseUrl is not null)
        {
            sitemap.BaseUrl = registration.BaseUrl;
            meta.BaseUrl = registration.BaseUrl;
        }

        registration.Sitemap?.Invoke(sitemap);
        registration.Robots?.Invoke(robots);
        registration.Meta?.Invoke(meta);

        return new SeoHostSettings(registration.Host, sitemap, robots, meta);
    }
}
