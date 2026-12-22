namespace CAP.SSO.Enums;

/// <summary>Why CAP will not accept a redirect or post-logout URI. See <see cref="Validation.RedirectUriRules"/>.</summary>
public enum RedirectUriError
{
    /// <summary>No value was supplied.</summary>
    Missing,

    /// <summary>Not an absolute URI. A relative path has no origin, so it cannot be matched at authorize.</summary>
    NotAbsolute,

    /// <summary>A scheme other than http or https. A custom scheme is not accepted.</summary>
    UnsupportedScheme,

    /// <summary>Carries a fragment, which the specification forbids on these URIs.</summary>
    ContainsFragment,

    /// <summary>http on something other than a loopback address. Use https, or 127.0.0.1 for development.</summary>
    HttpNotLoopback
}
