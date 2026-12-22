using CAP.SSO.Enums;

namespace CAP.SSO.Validation;

/// <summary>
/// What CAP accepts as a redirect or post-logout URI. Check a value here before asking a CAP operator to
/// register it: CAP's own settings page validates through this class, so what passes here is accepted there.
/// </summary>
public static class RedirectUriRules
{
    /// <summary>
    /// Checks one URI. Returns null when it is acceptable, and sets <paramref name="uri"/> to the parsed
    /// value; returns the reason and leaves it null otherwise.
    /// </summary>
    public static RedirectUriError? Validate(string? value, out Uri? uri)
    {
        uri = null;

        if (string.IsNullOrWhiteSpace(value))
            return RedirectUriError.Missing;

        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var parsed))
            return RedirectUriError.NotAbsolute;

        if (parsed.Scheme != Uri.UriSchemeHttps && parsed.Scheme != Uri.UriSchemeHttp)
            return RedirectUriError.UnsupportedScheme;

        if (!string.IsNullOrEmpty(parsed.Fragment))
            return RedirectUriError.ContainsFragment;

        //Everything crossing these endpoints is a bearer credential, so http is loopback only.
        if (parsed.Scheme == Uri.UriSchemeHttp && !parsed.IsLoopback)
            return RedirectUriError.HttpNotLoopback;

        uri = parsed;
        return null;
    }

    /// <summary>Whether CAP would accept this URI. Use <see cref="Validate"/> to report why it would not.</summary>
    public static bool IsValid(string? value) => Validate(value, out _) is null;
}
