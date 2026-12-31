using Microsoft.AspNetCore.Http;

namespace JC.Web.SEO.Helpers;

/// <summary>
/// Matches a request's host the way ASP.NET Core matches <c>[Host]</c> and <c>RequireHost</c>:
/// <c>example.com</c>, <c>*.example.com</c> for any subdomain, or <c>*</c>, each with an optional port.
/// </summary>
internal static class HostPattern
{
    private const string Any = "*";
    private const string SubdomainPrefix = "*.";

    public static bool Matches(string pattern, HttpRequest request)
    {
        var expected = new HostString(pattern);
        return MatchesPort(expected.Port, request) && MatchesHost(expected.Host, request.Host.Host);
    }

    // A port on its own, such as ":5000", matches any host.
    public static bool IsWildcard(string pattern)
        => pattern.StartsWith(Any, StringComparison.Ordinal) || pattern.StartsWith(':');

    private static bool MatchesHost(string expected, string actual)
    {
        // Empty when the pattern is only a port, such as ":5000".
        if (expected is Any or "")
            return true;

        // Keeps the dot, so "*.example.com" matches neither "example.com" nor "badexample.com".
        return expected.StartsWith(SubdomainPrefix, StringComparison.Ordinal)
            ? actual.EndsWith(expected[1..], StringComparison.OrdinalIgnoreCase)
            : string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase);
    }

    private static bool MatchesPort(int? expected, HttpRequest request)
        => expected is null || expected == (request.Host.Port ?? (request.IsHttps ? 443 : 80));
}
