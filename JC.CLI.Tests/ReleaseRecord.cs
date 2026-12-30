using System.Text.RegularExpressions;

namespace JC.CLI.Tests;

/// <summary>Checks package versions against the release notes index. Each check returns the problem, or null.</summary>
/// <param name="index">The contents of Documentation/Release-Notes/README.md.</param>
/// <param name="documentExists">Whether a document exists, by its path relative to the index.</param>
public class ReleaseRecord(string index, Func<string, bool> documentExists)
{
    private const string Global = "Global";

    /// <summary>Packages with their own versions, separate from the suite.</summary>
    public static readonly string[] SeparatelyVersioned = ["CAP.SSO", "JC.CLI"];

    // A JC.Core patch does not bump these, so Global does not cover them
    private static readonly string[] NotGlobal = ["JC.SqlServer.Hangfire", .. SeparatelyVersioned];

    private readonly List<string[]> _rows = index.Split('\n')
        .Where(line => line.StartsWith('|'))
        .Select(line => line.Trim().Trim('|').Split('|').Select(cell => cell.Trim()).ToArray())
        .ToList();

    public string? MajorProblem(Version version) => DocumentProblem($"v{version.Major}.0.0", $"v{version.Major}.0.0.md");

    public string? MinorProblem(Version version) => version.Minor == 0
        ? null
        : DocumentProblem($"{version.Major}.{version.Minor}.0", $"Minor/v{version.Major}.{version.Minor}.0.md");

    public string? PatchProblem(string package, Version version)
    {
        if (SeparatelyVersioned.Contains(package))
            return _rows.Any(row => row.Length > 1 && Names(row).Contains(package) && row.Any(cell => Mentions(cell, version)))
                ? null
                : $"No patch row names {package} and gives its version, {version}.";

        if (version.Build == 0)
            return null;

        return _rows.Any(row => row.Length > 1 && row[0] == version.ToString() && Covers(row, package))
            ? null
            : $"No {version} patch row covers {package}.";
    }

    private string? DocumentProblem(string label, string path)
    {
        if (!documentExists(path))
            return $"{path} does not exist.";
        return _rows.Any(row => row[0] == $"[{label}]({path})") ? null : $"The index has no row linking [{label}]({path}).";
    }

    private static bool Covers(string[] row, string package) =>
        Names(row).Contains(package) || (Names(row).Contains(Global) && !NotGlobal.Contains(package));

    private static string[] Names(string[] row) =>
        row[1].Replace("<br/>", ",").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    private static bool Mentions(string text, Version version) =>
        Regex.IsMatch(text, $@"(?<![\d.]){Regex.Escape(version.ToString())}(?!\.?\d)");
}
