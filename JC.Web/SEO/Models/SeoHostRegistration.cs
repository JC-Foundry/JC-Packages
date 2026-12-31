using JC.Web.SEO.Models.Options;

namespace JC.Web.SEO.Models;

/// <summary>What <c>AddSeoHost</c> was given for one host.</summary>
internal sealed record SeoHostRegistration(
    string Host,
    string? BaseUrl,
    Action<SitemapOptions>? Sitemap,
    Action<RobotsOptions>? Robots,
    Action<SeoMetaOptions>? Meta);

/// <summary>A host's complete options: the shared ones with its own changes applied.</summary>
internal sealed record SeoHostSettings(string Host, SitemapOptions Sitemap, RobotsOptions Robots, SeoMetaOptions Meta);
