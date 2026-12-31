using System.Text.RegularExpressions;
using JC.CLI.Helpers;
using JC.CLI.Models;
using Xunit;

namespace JC.CLI.Tests;

public class PackagedGuidesTests(PackedSuite suite) : IClassFixture<PackedSuite>
{
    [Fact]
    public void Every_guide_ships_once_in_the_package_it_belongs_to()
    {
        var documentation = Path.Combine(Repository.Root, "Documentation");
        var expected = Directory.GetDirectories(documentation, "JC.*")
            .SelectMany(folder => Directory.GetFiles(folder, "*.md", SearchOption.AllDirectories))
            .Select(file => Path.GetRelativePath(documentation, file).Replace('\\', '/'))
            .Select(file => $"{file.Split('/')[0]}: docs/{file}");

        var actual = suite.Files.SelectMany(package => package.Value
            .Where(file => file.StartsWith("docs/", StringComparison.Ordinal))
            .Select(file => $"{package.Key}: {file}"));

        Assert.Equal(expected.Order(StringComparer.Ordinal), actual.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Every_suite_package_ships_all_the_release_notes()
    {
        var folder = Path.Combine(Repository.Root, "Documentation", "Release-Notes");
        var expected = Directory.GetFiles(folder, "*.md", SearchOption.AllDirectories)
            .Select(file => $"release-notes/{Path.GetRelativePath(folder, file).Replace('\\', '/')}")
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.All(suite.Files.Where(p => p.Key != "CAP.SSO"), package => Assert.Equal(
            expected,
            package.Value.Where(f => f.StartsWith("release-notes/", StringComparison.Ordinal)).Order(StringComparer.Ordinal)));
    }

    [Fact]
    public void Every_Tailwind_safelist_ships_in_its_package()
    {
        var expected = suite.Files.Keys
            .Where(id => Directory.Exists(Path.Combine(Repository.Root, id)))
            .SelectMany(id => Directory.GetFiles(Path.Combine(Repository.Root, id), "*.tailwind.css", SearchOption.AllDirectories)
                .Select(file => Path.GetRelativePath(Repository.Root, file).Replace('\\', '/'))
                .Where(file => !file.Contains("/bin/") && !file.Contains("/obj/"))
                .Select(file => $"{id}: contentFiles/any/any/{Path.GetFileName(file)}"))
            .Order(StringComparer.Ordinal)
            .ToList();

        var actual = suite.Files.SelectMany(package => package.Value
            .Where(file => file.EndsWith(".tailwind.css", StringComparison.Ordinal))
            .Select(file => $"{package.Key}: {file}"));

        Assert.NotEmpty(expected);
        Assert.Equal(expected, actual.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Every_package_has_guidance() => Assert.All(suite.Packages, p => Assert.True(
        p.Guides.Count > 0 || suite.Packages.Any(x => GuideSources.Parents.TryGetValue(p.Id, out var s) && x.Id == s.Parent),
        $"{p.Id} has no guides, parent or README"));

    [Fact]
    public void Links_work_with_the_whole_suite_restored() => AssertLinks(suite.Packages);

    [Fact]
    public void Links_work_with_each_package_on_its_own() => Assert.All(suite.Packages, p => AssertLinks([p]));

    private void AssertLinks(IReadOnlyList<RestoredPackage> packages)
    {
        var releaseNotes = ReleaseNotesSource.Find(packages);
        var available = packages.SelectMany(p => p.Guides).Concat(releaseNotes?.ReleaseNotes ?? []).Select(g => g.OutputPath).ToHashSet();
        var broken = new List<string>();

        foreach (var package in packages)
        {
            var pinned = new Regex($"^{Regex.Escape(package.RepositoryUrl)}/(blob|tree)/{package.Commit}/");
            var outputPaths = GuideResolver.OutputPaths(package, packages);
            foreach (var guide in package == releaseNotes ? package.Guides.Concat(package.ReleaseNotes) : package.Guides)
            {
                var markdown = LinkRewriter.Rewrite(File.ReadAllText(guide.SourcePath), guide, package, outputPaths);
                if (markdown.Contains("(link unavailable)") || markdown.Contains($"{package.RepositoryUrl}/blob/master"))
                    broken.Add($"{guide.OutputPath}: unavailable or unpinned link");

                foreach (var target in MarkdownFile.Links(markdown))
                {
                    var path = target.Split('#')[0];
                    var works = pinned.IsMatch(path)
                        ? Path.Exists(Path.Combine(Repository.Root, pinned.Replace(path, "")))
                        : path.Contains("://") || path == "" || available.Contains(Combine(guide.OutputPath, path));
                    if (!works)
                        broken.Add($"{guide.OutputPath}: {target}");
                }
            }
        }

        Assert.True(broken.Count == 0, string.Join(Environment.NewLine, broken));
    }

    private static string Combine(string fromFile, string link) =>
        new Uri(new Uri("file:///" + fromFile), link).AbsolutePath.TrimStart('/');
}
