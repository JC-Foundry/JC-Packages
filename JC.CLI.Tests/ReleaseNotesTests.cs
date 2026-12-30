using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace JC.CLI.Tests;

public partial class ReleaseNotesTests
{
    private static readonly string Folder = Path.Combine(Repository.Root, "Documentation", "Release-Notes");

    private static readonly ReleaseRecord Record = new(
        File.ReadAllText(Path.Combine(Folder, "README.md")),
        path => File.Exists(Path.Combine(Folder, path)));

    private static readonly Dictionary<string, Version> Versions = Directory.GetDirectories(Repository.Root)
        .SelectMany(folder => Directory.GetFiles(folder, "*.csproj"))
        .Select(project => XDocument.Load(project).Root!)
        .Where(project => project.Descendants("PackageId").Any())
        .ToDictionary(p => p.Descendants("PackageId").Single().Value, p => Version.Parse(p.Descendants("Version").Single().Value));

    private static IEnumerable<KeyValuePair<string, Version>> Suite =>
        Versions.Where(p => !ReleaseRecord.SeparatelyVersioned.Contains(p.Key));

    [GeneratedRegex("const string PackageVersion = \"(?<version>[^\"]+)\"")]
    private static partial Regex PackageVersionPattern();

    // The repository

    [Fact]
    public void Every_major_version_has_a_document_and_a_row() => AssertNone(Suite.Select(p => Record.MajorProblem(p.Value)));

    [Fact]
    public void Every_minor_version_has_a_document_and_a_row() => AssertNone(Suite.Select(p => Record.MinorProblem(p.Value)));

    [Fact]
    public void Every_patch_has_a_row_covering_the_package() => AssertNone(Versions.Select(p => Record.PatchProblem(p.Key, p.Value)));

    [Fact]
    public void CoreHelpers_has_the_version_of_JC_Core()
    {
        var source = File.ReadAllText(Path.Combine(Repository.Root, "JC.Core", "Helpers", "CoreHelpers.cs"));

        Assert.Equal(Versions["JC.Core"].ToString(), PackageVersionPattern().Match(source).Groups["version"].Value);
    }

    [Fact]
    public void Suite_packages_share_a_major_and_minor_version()
    {
        var core = Versions["JC.Core"];

        AssertNone(Suite
            .Where(p => (p.Value.Major, p.Value.Minor) != (core.Major, core.Minor))
            .Select(p => $"{p.Key} is {p.Value}, but JC.Core is {core}."));
    }

    private static void AssertNone(IEnumerable<string?> problems)
    {
        var found = problems.OfType<string>().Distinct().ToList();
        Assert.True(found.Count == 0, string.Join(Environment.NewLine, found));
    }

    // The checks themselves

    private const string Index = """
        | [v9.0.0](v9.0.0.md) | 1 May | Big |
        | [9.1.0](Minor/v9.1.0.md) | 2 May | Small |
        | 9.1.4 | Global, JC.CLI | 6 May | JC.CLI 1.2.0 |
        | 9.1.3 | JC.Github | 5 May | Mentions JC.Web and 9.1.9 |
        | 9.1.2 | JC.Identity<br/>JC.CAP, CAP.SSO | 4 May | Takes CAP.SSO 2.0.10 |
        | 9.1.1 | Global, JC.SqlServer.Hangfire | 3 May | x |
        """;

    private static ReleaseRecord Sample(params string[] documents) => new(Index, documents.Contains);

    [Fact]
    public void Major_needs_both_the_document_and_the_row()
    {
        Assert.Null(Sample("v9.0.0.md").MajorProblem(new Version(9, 1, 1)));
        Assert.NotNull(Sample().MajorProblem(new Version(9, 1, 1)));
        Assert.NotNull(Sample("v10.0.0.md").MajorProblem(new Version(10, 0, 0)));
    }

    [Fact]
    public void Minor_needs_both_the_document_and_the_row()
    {
        Assert.Null(Sample().MinorProblem(new Version(9, 0, 3)));
        Assert.Null(Sample("Minor/v9.1.0.md").MinorProblem(new Version(9, 1, 1)));
        Assert.NotNull(Sample().MinorProblem(new Version(9, 1, 1)));
        Assert.NotNull(Sample("Minor/v9.2.0.md").MinorProblem(new Version(9, 2, 0)));
    }

    [Theory]
    [InlineData("JC.Web", "9.1.0", true)]
    [InlineData("JC.Core", "9.1.1", true)]
    [InlineData("JC.SqlServer.Hangfire", "9.1.1", true)]
    [InlineData("JC.Identity", "9.1.2", true)]
    [InlineData("JC.CAP", "9.1.2", true)]
    [InlineData("JC.Github", "9.1.3", true)]
    [InlineData("JC.CLI", "1.2.0", true)]
    [InlineData("CAP.SSO", "2.0.10", true)]
    [InlineData("JC.Web", "9.1.3", false)]
    [InlineData("JC.Identity.Shared", "9.1.2", false)]
    [InlineData("JC.SqlServer.Hangfire", "9.1.4", false)]
    [InlineData("JC.Github", "9.1.9", false)]
    [InlineData("JC.CLI", "1.2.1", false)]
    [InlineData("CAP.SSO", "2.0.1", false)]
    public void Patch_needs_a_row_covering_the_package(string package, string version, bool covered) =>
        Assert.Equal(covered, Sample().PatchProblem(package, Version.Parse(version)) is null);
}
