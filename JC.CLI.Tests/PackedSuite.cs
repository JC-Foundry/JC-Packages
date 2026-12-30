using System.Diagnostics;
using System.IO.Compression;
using JC.CLI.Helpers;
using JC.CLI.Models;

namespace JC.CLI.Tests;

/// <summary>Packs the whole suite once, in a temporary folder, and reads the archives.</summary>
public sealed class PackedSuite : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("jc-packed-suite-").FullName;

    public IReadOnlyDictionary<string, IReadOnlyList<string>> Files { get; }

    public IReadOnlyList<RestoredPackage> Packages { get; }

    public PackedSuite()
    {
        var feed = Path.Combine(_folder, "feed");
        Pack(feed);

        var files = new Dictionary<string, IReadOnlyList<string>>();
        var packages = new List<RestoredPackage>();
        foreach (var archive in Directory.GetFiles(feed, "*.nupkg"))
        {
            var folder = Path.Combine(_folder, "extracted", Path.GetFileNameWithoutExtension(archive));
            using var zip = ZipFile.OpenRead(archive);
            var entries = zip.Entries.Select(e => e.FullName).ToList();
            zip.ExtractToDirectory(folder);

            var id = Path.GetFileNameWithoutExtension(entries.Single(e => e.EndsWith(".nuspec", StringComparison.Ordinal)));
            if (id == "JC.CLI")
                continue; // The tool itself, which applications do not reference

            var version = Path.GetFileNameWithoutExtension(archive)[(id.Length + 1)..];
            files.Add(id, entries);
            packages.Add(RestoredPackageReader.ReadPackage(folder, id, version, [new PackageUse("App", "net10.0", true)], entries)!);
        }

        Files = files;
        Packages = packages;
    }

    private void Pack(string feed)
    {
        // Separate artifacts, so the repository's own build output is untouched
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = Repository.Root,
            RedirectStandardOutput = true,
            ArgumentList =
            {
                "pack", "JC-Packages.sln", "-c", "Release", "-o", feed,
                "--artifacts-path", Path.Combine(_folder, "artifacts"), "-nodeReuse:false"
            }
        };
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
            throw new InvalidOperationException(output);
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);
}
