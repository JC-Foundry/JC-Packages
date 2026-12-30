using Xunit;

namespace JC.CLI.Tests;

public class RepositoryLinksTests
{
    private const string MasterUrl = "https://github.com/JC-Foundry/JC-Packages/blob/master/";
    private const string MasterFolderUrl = "https://github.com/JC-Foundry/JC-Packages/tree/master/";

    private static readonly string[] SkippedFolders = ["bin", "obj", "artifacts"];

    [Fact]
    public void Every_link_points_to_a_file_and_section_that_exist()
    {
        var broken = MarkdownFiles(Repository.Root)
            .SelectMany(file => MarkdownFile.Links(File.ReadAllText(file))
                .Where(link => !Works(file, link))
                .Select(link => $"{Path.GetRelativePath(Repository.Root, file)}: {link}"))
            .ToList();

        Assert.True(broken.Count == 0, string.Join(Environment.NewLine, broken));
    }

    [Theory]
    [InlineData("## HTML sanitisation", "html-sanitisation")]
    [InlineData("## `AddCore` — service registration", "addcore--service-registration")]
    [InlineData("## IRepository\\<T\\>", "irepositoryt")]
    [InlineData("## Same\n## Same", "same-1")]
    public void Anchors_match_GitHub(string markdown, string expected) => Assert.Contains(expected, MarkdownFile.Anchors(markdown));

    private static IEnumerable<string> MarkdownFiles(string folder) =>
        Directory.GetFiles(folder, "*.md").Concat(Directory.GetDirectories(folder)
            .Where(d => !Path.GetFileName(d).StartsWith('.') && !SkippedFolders.Contains(Path.GetFileName(d)))
            .SelectMany(MarkdownFiles));

    private static bool Works(string file, string link)
    {
        var parts = link.Split('#', 2);
        var path = parts[0];
        string target;
        if (path.StartsWith(MasterUrl, StringComparison.Ordinal))
            target = Path.Combine(Repository.Root, path[MasterUrl.Length..]);
        else if (path.StartsWith(MasterFolderUrl, StringComparison.Ordinal))
            target = Path.Combine(Repository.Root, path[MasterFolderUrl.Length..]);
        else if (path.Contains(':'))
            return true;
        else
            target = path == "" ? file : Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, path));

        if (!Path.Exists(target))
            return false;

        return parts.Length == 1 || !target.EndsWith(".md", StringComparison.Ordinal)
                                 || MarkdownFile.Anchors(File.ReadAllText(target)).Contains(parts[1]);
    }
}
