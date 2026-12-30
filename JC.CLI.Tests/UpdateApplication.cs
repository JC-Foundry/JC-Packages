using JC.CLI.Services;
using NuGet.Frameworks;
using NuGet.Packaging;
using NuGet.Packaging.Core;
using NuGet.Versioning;

namespace JC.CLI.Tests;

/// <summary>A temporary application with its own feed and package folder, so updates and restores are real but offline.</summary>
public sealed class UpdateApplication : IDisposable
{
    public string Root { get; } = Directory.CreateTempSubdirectory("jc-cli-update-").FullName;
    public string Console { get; private set; } = "";

    private string Feed => Path.Combine(Root, "feed");

    public UpdateApplication()
    {
        Directory.CreateDirectory(Feed);
        Configure("""<add key="Test" value="./feed" />""");
    }

    public void Configure(string sources) => Write("nuget.config", $"""
        <configuration>
          <config><add key="globalPackagesFolder" value="./packages" /></config>
          <packageSources><clear />{sources}</packageSources>
          <fallbackPackageFolders><clear /></fallbackPackageFolders>
        </configuration>
        """);

    /// <summary>Publishes a package. Dependencies are written as "JC.Core 8.2.0".</summary>
    public void Publish(string id, string version, params string[] dependencies)
    {
        var builder = new PackageBuilder { Id = id, Version = NuGetVersion.Parse(version), Description = "d" };
        builder.Authors.Add("a");
        builder.Repository = new RepositoryMetadata("git", "https://github.com/JC-Foundry/JC-Packages", "", $"commit-{version}");
        builder.DependencyGroups.Add(new PackageDependencyGroup(
            NuGetFramework.Parse("net10.0"),
            dependencies.Select(d => d.Split(' ')).Select(d => new PackageDependency(d[0], VersionRange.Parse(d[1])))));
        AddFile(builder, "lib/net10.0/_._", "");
        AddFile(builder, $"docs/{id}/Setup.md", $"{id} {version}");

        using var stream = File.Create(Path.Combine(Feed, $"{id}.{version}.nupkg"));
        builder.Save(stream);
    }

    private static void AddFile(PackageBuilder builder, string path, string content) =>
        builder.Files.Add(new PhysicalPackageFile(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(content))) { TargetPath = path });

    /// <summary>Adds a project whose references are written as "JC.Core 8.2.0".</summary>
    public void Project(string name, params string[] references)
    {
        var items = references.Select(r => r.Split(' ')).Select(r => $"""    <PackageReference Include="{r[0]}" Version="{r[1]}" />""");
        Write($"{name}/{name}.csproj", $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
              <ItemGroup>
            {string.Join('\n', items)}
              </ItemGroup>
            </Project>
            """);
        WriteSolution();
    }

    public void WriteSolution()
    {
        var projects = Directory.GetFiles(Root, "*.csproj", SearchOption.AllDirectories).Order()
            .Select(p => $"""<Project Path="{Path.GetRelativePath(Root, p).Replace('\\', '/')}" />""");
        Write("App.slnx", $"<Solution>{string.Concat(projects)}</Solution>");
    }

    public async Task<int> Update(params string[] args)
    {
        await using var writer = new StringWriter();
        var exitCode = await new UpdateCommand(Root, writer, writer).Run(["update", .. args]);
        Console = writer.ToString();
        return exitCode;
    }

    public int SyncDocs()
    {
        using var writer = new StringWriter();
        return new DocsCommand(Root, writer, writer).Run(["docs", "sync"]);
    }

    public string Read(string path = "App/App.csproj") => File.ReadAllText(Path.Combine(Root, path));

    public byte[] ReadBytes(string path) => File.ReadAllBytes(Path.Combine(Root, path));

    public void Write(string path, string content) => WriteBytes(path, System.Text.Encoding.UTF8.GetBytes(content));

    public void WriteBytes(string path, byte[] content)
    {
        var full = Path.Combine(Root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, content);
    }

    public void Dispose() => Directory.Delete(Root, recursive: true);
}
