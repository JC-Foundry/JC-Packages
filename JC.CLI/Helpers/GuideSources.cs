namespace JC.CLI.Helpers;

/// <summary>Where to find guidance for packages that ship no guides of their own.</summary>
public static class GuideSources
{
    /// <summary>Packages whose README is their only guide.</summary>
    public static readonly IReadOnlySet<string> ReadmePackages =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "CAP.SSO", "JC.SqlServer.Hangfire" };

    /// <summary>Packages documented by the package they depend on. A null file means all of its guides.</summary>
    public static readonly IReadOnlyDictionary<string, (string Parent, string? File)> Parents =
        new Dictionary<string, (string, string?)>(StringComparer.OrdinalIgnoreCase)
        {
            ["JC.FileStorage.Web"] = ("JC.FileStorage", null),
            ["JC.Identity.Shared.Web"] = ("JC.Identity.Shared", null),
            ["JC.MySql"] = ("JC.Core", "Database-Setup.md"),
            ["JC.SqlServer"] = ("JC.Core", "Database-Setup.md")
        };
}
