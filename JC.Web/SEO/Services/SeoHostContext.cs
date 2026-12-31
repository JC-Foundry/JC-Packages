using JC.Web.SEO.Models.Options;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace JC.Web.SEO.Services;

/// <inheritdoc />
internal sealed class SeoHostContext(
    IHttpContextAccessor httpContextAccessor,
    SeoHostResolver resolver,
    IOptions<SeoMetaOptions> sharedMeta) : ISeoHostContext
{
    /// <inheritdoc />
    public string Host => httpContextAccessor.HttpContext?.Request.Host.Host ?? string.Empty;

    /// <inheritdoc />
    public SeoMetaOptions Meta
        => httpContextAccessor.HttpContext is { } context && resolver.Find(context.Request) is { } settings
            ? settings.Meta
            : sharedMeta.Value;
}
