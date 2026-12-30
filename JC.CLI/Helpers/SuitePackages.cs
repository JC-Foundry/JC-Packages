namespace JC.CLI.Helpers;

/// <summary>Recognises JC packages by id, for references that may not be restored.</summary>
public static class SuitePackages
{
    public const string ToolId = "JC.CLI";

    private const string Prefix = "JC.";
    private const string SsoId = "CAP.SSO";

    /// <summary>Whether the package shares the suite's major and minor version.</summary>
    public static bool IsInSuite(string id) =>
        id.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) && !id.Equals(ToolId, StringComparison.OrdinalIgnoreCase);

    public static bool IsUpdatable(string id) => IsInSuite(id) || id.Equals(SsoId, StringComparison.OrdinalIgnoreCase);
}
