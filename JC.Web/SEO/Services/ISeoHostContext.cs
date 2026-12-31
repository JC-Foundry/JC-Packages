using JC.Web.SEO.Models.Options;

namespace JC.Web.SEO.Services;

/// <summary>
/// The current request's host and the SEO settings that apply to it. Use it with
/// <see cref="Helpers.SeoBuilder"/>, or in an <see cref="ISitemapUrlProvider"/> whose URLs differ by host.
/// </summary>
/// <example>
/// <code>
/// var head = new SeoBuilder(seoHost.Meta).Title("Widget").Build();
/// </code>
/// </example>
public interface ISeoHostContext
{
    /// <summary>The host the application received, without a port. Empty outside a request.</summary>
    string Host { get; }

    /// <summary>The meta defaults for this host, or the shared ones when it has none of its own.</summary>
    SeoMetaOptions Meta { get; }
}
