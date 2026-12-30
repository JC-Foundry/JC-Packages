using System.Text.RegularExpressions;
using JC.CLI.Models;

namespace JC.CLI.Helpers;

/// <summary>Points a guide's relative links at local guides, or at GitHub where there is no local copy.</summary>
public static partial class LinkRewriter
{
    private static readonly string[] RepositoryViews = ["blob", "tree"];

    // Code spans are matched too, so that link-like text inside them is skipped
    [GeneratedRegex(@"\[(?<text>(?:[^\[\]]|\[[^\[\]]*\])*)\]\((?<target>[^)\s]+)\)|`[^`]*`")]
    private static partial Regex LinkPattern();

    [GeneratedRegex("^[a-z][a-z0-9+.-]*:", RegexOptions.IgnoreCase)]
    private static partial Regex AbsoluteUrlPattern();

    /// <param name="markdown">The guide as packaged.</param>
    /// <param name="guide">The guide being rewritten.</param>
    /// <param name="package">The package that contains it.</param>
    /// <param name="outputPaths">Output path of each guide it can link to, by repository path.</param>
    public static string Rewrite(
        string markdown,
        Guide guide,
        RestoredPackage package,
        IReadOnlyDictionary<string, string> outputPaths)
    {
        var lines = markdown.Split('\n');
        var inCodeBlock = false;

        for (var i = 0; i < lines.Length; i++)
        {
            if (lines[i].TrimStart().StartsWith("```", StringComparison.Ordinal))
                inCodeBlock = !inCodeBlock;
            else if (!inCodeBlock)
                lines[i] = LinkPattern().Replace(lines[i], m => RewriteLink(m, guide, package, outputPaths));
        }

        return string.Join('\n', lines);
    }

    private static string RewriteLink(
        Match match,
        Guide guide,
        RestoredPackage package,
        IReadOnlyDictionary<string, string> outputPaths)
    {
        var target = match.Groups["target"].Value;
        if (!match.Groups["target"].Success || target.StartsWith('#'))
            return match.Value;

        // READMEs link to the repository's master branch, which may be newer than the package
        var view = RepositoryViews.FirstOrDefault(
            v => target.StartsWith($"{package.RepositoryUrl}/{v}/master/", StringComparison.OrdinalIgnoreCase));
        if (view is null && AbsoluteUrlPattern().IsMatch(target))
            return match.Value;

        var text = match.Groups["text"].Value;
        var anchorStart = target.IndexOf('#');
        var path = anchorStart < 0 ? target : target[..anchorStart];
        var anchor = anchorStart < 0 ? "" : target[anchorStart..];

        var repositoryPath = view is null
            ? Resolve(guide.RepositoryPath, path)
            : path[$"{package.RepositoryUrl}/{view}/master/".Length..];
        if (repositoryPath is not null && outputPaths.TryGetValue(repositoryPath, out var outputPath))
        {
            // The index has none of the guide's sections
            if (outputPath == IndexRenderer.FileName)
                anchor = "";
            return $"[{text}]({RelativePath(guide.OutputPath, outputPath)}{anchor})";
        }

        return repositoryPath is null || package.Commit is null
            ? $"{text} (link unavailable)"
            : $"[{text}]({package.RepositoryUrl}/{view ?? "blob"}/{package.Commit}/{repositoryPath}{anchor})";
    }

    /// <summary>Resolves a link against the guide holding it. Null when it leaves the repository.</summary>
    private static string? Resolve(string fromPath, string link)
    {
        var segments = fromPath.Split('/').SkipLast(1).ToList();
        foreach (var segment in link.Split('/'))
        {
            if (segment is "." or "")
                continue;

            if (segment != "..")
            {
                segments.Add(segment);
                continue;
            }

            if (segments.Count == 0)
                return null;
            segments.RemoveAt(segments.Count - 1);
        }

        return string.Join('/', segments);
    }

    private static string RelativePath(string fromFile, string toFile)
    {
        var from = fromFile.Split('/').SkipLast(1).ToList();
        var to = toFile.Split('/');
        var shared = from.Zip(to.SkipLast(1)).TakeWhile(p => p.First == p.Second).Count();

        return string.Join('/', Enumerable.Repeat("..", from.Count - shared).Concat(to.Skip(shared)));
    }
}
