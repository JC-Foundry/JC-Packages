using System.Diagnostics.CodeAnalysis;

namespace JC.Web.SEO.Helpers;

/// <summary>Resolves sitemap, canonical and image URLs against the site's base URL.</summary>
internal static class SeoUrlResolver
{
    private const string HttpPrefix = "http:";
    private const string HttpsPrefix = "https:";

    /// <summary>Resolves a URL to its absolute form, or null when it is not a usable web URL.</summary>
    /// <param name="baseUrl">The site's base URL. When blank, relative values are returned unchanged.</param>
    /// <param name="url">An HTTP(S) URL, a protocol-relative URL, or a site-relative path.</param>
    public static string? Resolve(string? baseUrl, string? url)
    {
        if (!IsSupported(url))
            return null;

        if (IsWebUrl(url) || string.IsNullOrWhiteSpace(baseUrl))
            return url;

        if (IsProtocolRelative(url))
            return (baseUrl.StartsWith(HttpPrefix, StringComparison.OrdinalIgnoreCase) ? HttpPrefix : HttpsPrefix) + url;

        return $"{baseUrl.TrimEnd('/')}/{url.TrimStart('/')}";
    }

    /// <summary>Whether the value is an HTTP(S) URL, a protocol-relative URL, or a site-relative path.</summary>
    public static bool IsSupported([NotNullWhen(true)] string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || url.StartsWith('\\'))
            return false;

        // Checked before parsing: Linux reads a rooted path such as "/about" as an absolute file URI.
        if (url.StartsWith('/'))
            return true;

        return IsWebUrl(url) || !Uri.TryCreate(url, UriKind.Absolute, out _);
    }

    private static bool IsProtocolRelative(string url)
        => url.StartsWith("//", StringComparison.Ordinal);

    private static bool IsWebUrl(string url)
        => Uri.TryCreate(url, UriKind.Absolute, out var absolute)
           && (absolute.Scheme == Uri.UriSchemeHttps || absolute.Scheme == Uri.UriSchemeHttp);
}
