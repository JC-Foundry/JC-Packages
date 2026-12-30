using System.Text;
using JC.CLI.Services;
using Xunit;

namespace JC.CLI.Tests;

public sealed class UpdateCommandTests : IDisposable
{
    private readonly UpdateApplication _app = new();

    public UpdateCommandTests()
    {
        foreach (var version in new[] { "8.1.0", "8.1.1", "8.2.0", "8.2.2", "9.0.0", "9.1.0-beta" })
        {
            _app.Publish("JC.Core", version);
            _app.Publish("JC.Web", version, $"JC.Core {version}");
        }

        _app.Publish("JC.Github", "8.1.0", "JC.Core 8.1.0");
        _app.Publish("JC.Github", "8.2.3", "JC.Core 8.2.2");
        _app.Publish("CAP.SSO", "2.0.0");
        _app.Publish("CAP.SSO", "2.0.1");
        _app.Publish("JC.CAP", "8.1.0", "CAP.SSO 2.0.0");
        _app.Publish("JC.CAP", "8.2.2", "CAP.SSO 2.0.1", "JC.Core 8.2.2");
    }

    private async Task Edit(params string[] args) =>
        Assert.True(await _app.Update([.. args, "--no-restore"]) == DocsCommand.Success, _app.Console);

    private async Task Refuses(string message, params string[] args)
    {
        var before = _app.Read();
        Assert.Equal(DocsCommand.Failure, await _app.Update([.. args, "--no-restore"]));
        Assert.Contains(message, _app.Console);
        Assert.Equal(before, _app.Read());
    }

    private void AssertReferences(string project, params string[] references)
    {
        foreach (var reference in references.Select(r => r.Split(' ')))
            Assert.Contains($"""Include="{reference[0]}" Version="{reference[1]}" """, _app.Read($"{project}/{project}.csproj"));
    }

    // Which version

    [Theory]
    [InlineData("8.2.2")]
    [InlineData("8.1.1", "--patch")]
    [InlineData("8.1.1", "-p")]
    [InlineData("9.0.0", "--major")]
    [InlineData("9.0.0", "-mj")]
    [InlineData("8.2.0", "--version", "8.2.0")]
    [InlineData("8.2.2", "--version", "8.2")]
    [InlineData("8.1.1", "--version", "8.1")]
    [InlineData("9.1.0-beta", "--version", "9.1.0-beta")]
    public async Task Moves_to_the_expected_version(string expected, params string[] args)
    {
        _app.Project("App", "JC.Core 8.1.0", "JC.Web 8.1.0", "Other.Package 1.0.0");
        await Edit(args);

        AssertReferences("App", $"JC.Core {expected}", $"JC.Web {expected}", "Other.Package 1.0.0");
    }

    [Fact]
    public async Task Each_package_gets_its_own_newest_patch()
    {
        _app.Project("App", "JC.Web 8.1.0", "JC.Github 8.1.0");
        await Edit("--version", "8.2");

        AssertReferences("App", "JC.Web 8.2.2", "JC.Github 8.2.3");
    }

    [Fact]
    public async Task Newer_versions_are_reported()
    {
        _app.Project("App", "JC.Web 8.1.0");

        await Edit("--patch");
        Assert.Contains("8.2.2 is available. Leave out --patch", _app.Console);
        Assert.Contains("9.0.0 is available", _app.Console);

        await Edit("--major");
        Assert.Contains("Version 9 has breaking changes. Upgrade steps: https://github.com/JC-Foundry/JC-Packages/blob/master/Documentation/Release-Notes/v9.0.0.md", _app.Console);
    }

    [Fact]
    public async Task Never_moves_back_unless_a_version_is_given()
    {
        _app.Project("App", "JC.Web 8.2.9");

        await Edit();
        Assert.Contains("Nothing to update.", _app.Console);

        await Edit("--version", "8.2.0");
        AssertReferences("App", "JC.Web 8.2.0");
    }

    [Fact]
    public async Task Stops_when_any_package_lacks_the_version()
    {
        _app.Project("App", "JC.Web 8.1.0", "JC.Github 8.1.0");

        await Refuses("JC.Web (newest is 9.1.0-beta)", "--version", "8.2.3");
        await Edit("JC.Github", "--version", "8.2.3");
        AssertReferences("App", "JC.Web 8.1.0", "JC.Github 8.2.3");
    }

    // Chosen packages

    [Fact]
    public async Task Only_named_packages_and_what_they_need_are_updated()
    {
        _app.Project("App", "JC.Github 8.1.0", "JC.Core 8.1.0", "JC.Web 8.1.0");
        _app.Project("Data", "JC.Core 8.1.1", "jc.github 8.1.0");
        await Edit("jc.GITHUB");

        AssertReferences("App", "JC.Github 8.2.3", "JC.Core 8.2.2", "JC.Web 8.1.0");
        AssertReferences("Data", "JC.Core 8.2.2", "jc.github 8.2.3");
        Assert.Contains("JC.Core 8.1.0, 8.1.1 -> 8.2.2 (needed by JC.Github 8.2.3)", _app.Console);
    }

    [Fact]
    public async Task Packages_that_cannot_be_updated_are_refused()
    {
        _app.Project("App", "JC.Github 8.1.0");

        await Refuses("No project references JC.Core directly", "JC.Core");
        await Refuses("Other.Package is not a JC package", "Other.Package");
        await Refuses("dotnet tool update JC.CLI", "JC.CLI");
    }

    [Fact]
    public async Task Cap_sso_ignores_a_suite_version_unless_a_package_needs_a_newer_one()
    {
        _app.Project("App", "CAP.SSO 2.0.0", "JC.Web 8.1.0");
        await Edit("--version", "8.2.2");
        AssertReferences("App", "CAP.SSO 2.0.0", "JC.Web 8.2.2");

        _app.Project("App", "CAP.SSO 2.0.0", "JC.CAP 8.1.0");
        await Edit("--version", "8.2.2");
        AssertReferences("App", "CAP.SSO 2.0.1", "JC.CAP 8.2.2");
    }

    [Fact]
    public async Task Major_versions_are_never_mixed()
    {
        _app.Project("App", "JC.Core 8.1.0", "JC.Web 8.1.0");
        await Refuses("This would mix major versions", "JC.Core", "--major");

        _app.Project("App", "JC.Github 8.1.0", "JC.Web 8.1.0");
        await Refuses("This would mix major versions", "JC.Web", "--version", "9.0.0");
    }

    [Fact]
    public async Task A_version_too_old_for_another_package_is_refused()
    {
        _app.Project("App", "JC.Core 8.2.2", "JC.Web 8.2.2");

        await Refuses("JC.Web 8.2.2 needs JC.Core 8.2.2 or later", "JC.Core", "--version", "8.1.0");
    }

    [Fact]
    public async Task Projects_on_different_majors_need_a_version()
    {
        _app.Project("App", "JC.Core 8.1.0");
        _app.Project("Data", "JC.Core 9.0.0");

        await Refuses("Projects reference different versions of JC.Core: 8.1.0, 9.0.0");
        await Edit("--version", "9.0.0");
        AssertReferences("App", "JC.Core 9.0.0");
    }

    // Files

    [Fact]
    public async Task Only_the_version_changes_in_the_file()
    {
        const string project = "<!-- JC.Web 8.1.0 é -->\r\n<Project>\n  <ItemGroup >\r\n"
            + "    <PackageReference  Version = '8.1.0'\r\n        Include='JC.Web'/>\r\n"
            + "    <!-- <PackageReference Include=\"JC.Web\" Version=\"8.1.0\" /> -->\n"
            + "    <PackageReference Include=\"JC.Core\"><Version> 8.1.0 </Version></PackageReference>\r\n"
            + "    <PackageReference Include=\"Other\" Version=\"8.1.0\" /></ItemGroup>\r\n</Project>\r\n\r\n";
        byte[] bytes = [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(project)];
        _app.WriteBytes("App/App.csproj", bytes);
        _app.WriteSolution();
        await Edit();

        var expected = project.Replace("Version = '8.1.0'", "Version = '8.2.2'").Replace("<Version> 8.1.0 <", "<Version> 8.2.2 <");
        Assert.Equal([.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(expected)], _app.ReadBytes("App/App.csproj"));
    }

    [Fact]
    public async Task Central_versions_are_updated()
    {
        _app.Write("App/App.csproj", """<Project><ItemGroup><PackageReference Include="JC.Web" /></ItemGroup></Project>""");
        _app.Write("Directory.Packages.props", """<Project><ItemGroup><PackageVersion Include="JC.Web" Version="8.1.0" /></ItemGroup></Project>""");
        _app.WriteSolution();
        await Edit();

        Assert.Contains("Version=\"8.2.2\"", _app.Read("Directory.Packages.props"));
    }

    [Theory]
    [InlineData("$(JcVersion)")]
    [InlineData("[8.1.0]")]
    [InlineData("8.*")]
    public async Task Versions_that_are_not_plain_are_refused(string version)
    {
        _app.Project("App", $"JC.Web {version}");

        await Refuses("This tool only changes plain versions");
    }

    [Fact]
    public async Task Dry_run_changes_nothing()
    {
        _app.Project("App", "JC.Web 8.1.0");
        var before = _app.Read();

        Assert.Equal(DocsCommand.Success, await _app.Update("--dry-run"));
        Assert.Contains("JC.Web 8.1.0 -> 8.2.2", _app.Console);
        Assert.Equal(before, _app.Read());
    }

    // Feeds

    [Fact]
    public async Task Nuget_org_is_never_used()
    {
        _app.Project("App", "JC.Web 8.1.0");
        _app.Configure("""<add key="nuget" value="https://api.nuget.org/v3/index.json" />""");

        await Refuses("nuget.org is not used for them");
    }

    [Fact]
    public async Task A_feed_that_cannot_be_read_stops_the_update()
    {
        _app.Project("App", "JC.Web 8.1.0");
        _app.Configure("""<add key="Test" value="./feed" /><add key="Gone" value="./no-such-folder" />""");

        await Refuses("The feed 'Gone' could not be read");
    }

    [Fact]
    public async Task A_newer_tool_is_reported()
    {
        _app.Project("App", "JC.Web 8.2.2");
        _app.Publish("JC.CLI", "99.0.0");
        await Edit();

        Assert.Contains("JC.CLI 99.0.0 is available", _app.Console);
    }

    // Restoring

    [Fact]
    public async Task Restores_and_syncs_the_guides_when_they_are_in_use()
    {
        _app.Project("App", "JC.Github 8.1.0");
        Assert.True(await _app.Update("--version", "8.1.0") == DocsCommand.Success, _app.Console);
        Assert.True(await _app.Update("--patch") == DocsCommand.Success, _app.Console);
        Assert.False(Directory.Exists(Path.Combine(_app.Root, "docs")));

        Assert.True(await _app.Update() == DocsCommand.Success, _app.Console);
        Assert.Contains("Updated and restored.", _app.Console);
        Assert.DoesNotContain("Guides synced", _app.Console);

        Assert.Equal(DocsCommand.Success, _app.SyncDocs());
        Assert.Equal("JC.Github 8.2.3", _app.Read("docs/pckg-docs/JC.Github/Setup.md"));

        Assert.True(await _app.Update("--version", "8.1.0") == DocsCommand.Success, _app.Console);
        Assert.Contains("Guides synced", _app.Console);
        Assert.Equal("JC.Github 8.1.0", _app.Read("docs/pckg-docs/JC.Github/Setup.md"));
    }

    [Fact]
    public async Task A_failed_restore_puts_every_file_back()
    {
        _app.Publish("JC.Web", "8.3.0", "Not.Published 1.0.0");
        _app.Project("App", "JC.Web 8.1.0");
        _app.Project("Data", "JC.Web 8.1.0");
        var before = (_app.Read(), _app.Read("Data/Data.csproj"));

        Assert.Equal(DocsCommand.Failure, await _app.Update());

        Assert.Contains("Not.Published", _app.Console);
        Assert.Contains("The restore failed, so the project files have been put back.", _app.Console);
        Assert.DoesNotContain("Restoring them failed too", _app.Console);
        Assert.Equal(before, (_app.Read(), _app.Read("Data/Data.csproj")));
        Assert.Contains("JC.Web/8.1.0", _app.Read("App/obj/project.assets.json"));
    }

    // Arguments

    [Theory]
    [InlineData("--patch", "--major")]
    [InlineData("--patch", "--version", "8.2.2")]
    [InlineData("--version")]
    [InlineData("--version", "8")]
    [InlineData("--version", "latest")]
    [InlineData("--unknown")]
    [InlineData("--solution", "App.slnx", "--project", "App/App.csproj")]
    public async Task Invalid_arguments_show_the_usage(params string[] args)
    {
        _app.Project("App", "JC.Web 8.1.0");

        await Refuses("Usage: dotnet jc update", args);
    }

    public void Dispose() => _app.Dispose();
}
