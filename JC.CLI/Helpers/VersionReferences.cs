using System.Text;
using System.Xml;
using System.Xml.Linq;
using JC.CLI.Models;
using NuGet.Versioning;

namespace JC.CLI.Helpers;

/// <summary>Finds and changes package versions in project files, leaving the rest of each file as it is.</summary>
public static class VersionReferences
{
    private static readonly string[] ItemNames = ["PackageReference", "PackageVersion", "GlobalPackageReference"];
    private static readonly string[] VersionNames = ["Version", "VersionOverride"];

    // MSBuild imports the nearest of each of these above a project
    private static readonly string[] SharedFiles = ["Directory.Packages.props", "Directory.Build.props", "Directory.Build.targets"];

    public static IReadOnlyList<VersionReference> Read(Selection selection) => selection.Projects
        .SelectMany(project => SharedFiles.Select(name => FindAbove(project, name)).OfType<string>().Prepend(project))
        .Distinct()
        .SelectMany(ReadFile)
        .ToList();

    /// <summary>The new contents of a file.</summary>
    public static byte[] Change(string file, IEnumerable<(VersionReference Reference, NuGetVersion Version)> changes)
    {
        var (text, encoding) = ReadText(file);
        var result = new StringBuilder(text);

        // Last first, so earlier positions stay right
        foreach (var (reference, version) in changes.OrderByDescending(c => c.Reference.Position))
            result.Remove(reference.Position, reference.RawVersion.Length)
                .Insert(reference.Position, version.ToNormalizedString());

        return [.. encoding.GetPreamble(), .. encoding.GetBytes(result.ToString())];
    }

    private static string? FindAbove(string project, string name)
    {
        for (var folder = Directory.GetParent(project); folder is not null; folder = folder.Parent)
        {
            var path = Path.Combine(folder.FullName, name);
            if (File.Exists(path))
                return path;
        }

        return null;
    }

    private static List<VersionReference> ReadFile(string file)
    {
        if (!File.Exists(file))
            throw new ToolException($"{file} does not exist.");

        var (text, _) = ReadText(file);
        XDocument document;
        try
        {
            document = XDocument.Parse(text, LoadOptions.SetLineInfo | LoadOptions.PreserveWhitespace);
        }
        catch (XmlException ex)
        {
            throw new ToolException($"{file} could not be read: {ex.Message}");
        }

        var references = new List<VersionReference>();
        foreach (var item in document.Descendants().Where(e => ItemNames.Contains(e.Name.LocalName)))
        {
            var id = ((string?)item.Attribute("Include") ?? (string?)item.Attribute("Update"))?.Trim();
            if (id is null || !SuitePackages.IsUpdatable(id))
                continue;

            foreach (var attribute in item.Attributes().Where(a => VersionNames.Contains(a.Name.LocalName)))
            {
                // The position is the attribute's name
                var quote = text.IndexOfAny(['"', '\''], Offset(text, attribute));
                references.Add(Create(id, attribute.Value, file, text, quote + 1));
            }

            foreach (var value in item.Elements().Where(e => VersionNames.Contains(e.Name.LocalName)).SelectMany(e => e.Nodes().OfType<XText>()))
                references.Add(Create(id, value.Value, file, text, Offset(text, value)));
        }

        return references;
    }

    private static VersionReference Create(string id, string value, string file, string text, int position)
    {
        var raw = value.Trim();
        var start = text.IndexOf(raw, position, StringComparison.Ordinal);
        if (start < 0 || !string.IsNullOrWhiteSpace(text[position..start]))
            throw new ToolException($"The version of {id} in {file} could not be located.");

        return new VersionReference(id, NuGetVersion.TryParseStrict(raw, out var version) ? version : null, raw, file, start);
    }

    private static int Offset(string text, IXmlLineInfo info)
    {
        var offset = 0;
        for (var line = 1; line < info.LineNumber; line++)
        {
            offset = text.IndexOfAny(['\r', '\n'], offset);
            offset += text[offset] == '\r' && offset + 1 < text.Length && text[offset + 1] == '\n' ? 2 : 1;
        }

        return offset + info.LinePosition - 1;
    }

    private static (string Text, Encoding Encoding) ReadText(string file)
    {
        // Refuses bytes it cannot decode, as writing them back would damage the file
        using var reader = new StreamReader(file, new UTF8Encoding(false, throwOnInvalidBytes: true));
        try
        {
            var text = reader.ReadToEnd();
            return (text, reader.CurrentEncoding);
        }
        catch (DecoderFallbackException)
        {
            throw new ToolException($"{file} is not saved as UTF-8.");
        }
    }
}
