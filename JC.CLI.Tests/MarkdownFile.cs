using System.Text.RegularExpressions;

namespace JC.CLI.Tests;

/// <summary>Reads the links and section anchors in Markdown.</summary>
public static partial class MarkdownFile
{
    [GeneratedRegex(@"\[(?:[^\[\]]|\[[^\[\]]*\])*\]\((?<target>[^)\s]+)\)|`[^`\n]*`")]
    private static partial Regex LinkPattern();

    [GeneratedRegex("^ *```.*?^ *```", RegexOptions.Singleline | RegexOptions.Multiline)]
    private static partial Regex CodeBlockPattern();

    [GeneratedRegex(@"^#{1,6} +(?<text>[^\r\n]+)", RegexOptions.Multiline)]
    private static partial Regex HeadingPattern();

    [GeneratedRegex(@"\[(?<text>[^\]]*)\]\([^)]*\)")]
    private static partial Regex HeadingLinkPattern();

    [GeneratedRegex(@"[^\w\- ]")]
    private static partial Regex AnchorRemovalPattern();

    public static IEnumerable<string> Links(string markdown) =>
        LinkPattern().Matches(CodeBlockPattern().Replace(markdown, ""))
            .Where(m => m.Groups["target"].Success)
            .Select(m => m.Groups["target"].Value);

    /// <summary>The anchors GitHub generates for the headings. Repeated headings are numbered.</summary>
    public static IReadOnlySet<string> Anchors(string markdown)
    {
        var anchors = new HashSet<string>();
        var counts = new Dictionary<string, int>();
        foreach (Match heading in HeadingPattern().Matches(CodeBlockPattern().Replace(markdown, "")))
        {
            var text = HeadingLinkPattern().Replace(heading.Groups["text"].Value, "${text}").Trim().ToLowerInvariant();
            var anchor = AnchorRemovalPattern().Replace(text, "").Replace(' ', '-');
            var count = counts.GetValueOrDefault(anchor);
            counts[anchor] = count + 1;
            anchors.Add(count == 0 ? anchor : $"{anchor}-{count}");
        }

        return anchors;
    }
}
