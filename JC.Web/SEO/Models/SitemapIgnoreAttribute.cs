namespace JC.Web.SEO.Models;

/// <summary>
/// Excludes a Razor Page or controller from sitemap route discovery. Place it on the page model or controller,
/// or use <c>@attribute [SitemapIgnore]</c> in a page without a model.
/// Has no effect on URLs supplied by an <see cref="Services.ISitemapUrlProvider"/> or added
/// explicitly through <see cref="Models.Options.SitemapOptions.Add"/>.
/// </summary>
/// <example>
/// <code>
/// [SitemapIgnore]
/// public class AdminDashboardModel : PageModel { }
/// </code>
/// </example>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class SitemapIgnoreAttribute : Attribute;
