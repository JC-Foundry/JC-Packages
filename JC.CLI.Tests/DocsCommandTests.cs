using System.Diagnostics;
using JC.CLI.Services;
using Xunit;
// ReSharper disable RedundantArgumentDefaultValue

namespace JC.CLI.Tests;

public sealed class DocsCommandTests : IDisposable
{
    private readonly TestApplication _app = new();

    private static TestPackage Core(string version = "8.2.1", bool isDirect = false) => new("JC.Core", version, new()
    {
        ["docs/JC.Core/Setup.md"] = $"core {version} [jobs](../JC.BackgroundJobs/Setup.md#part)",
        ["docs/JC.Core/Database-Setup.md"] = "db"
    }, isDirect);

    private static TestPackage Jobs(string version = "8.2.1") => new("JC.BackgroundJobs", version, new()
    {
        ["docs/JC.BackgroundJobs/Setup.md"] = $"jobs {version} [core](../JC.Core/Setup.md)"
    }, IsDirect: true);

    private static TestPackage MySql() => new("JC.MySql", "8.2.3", new() { ["README.md"] = "my" }, IsDirect: true);

    private void Sync(params string[] options) =>
        Assert.True(_app.Run(["sync", .. options]) == DocsCommand.Success, _app.Console);

    // Status and repeat runs

    [Fact]
    public void Status_writes_nothing_and_reports_when_a_sync_is_needed()
    {
        _app.Restore(Core());

        Assert.Equal(DocsCommand.SyncNeeded, _app.Run("status"));
        Assert.Contains("Missing  JC.Core/Setup.md", _app.Console);
        Assert.False(Directory.Exists(_app.Output));

        Sync();
        Assert.Equal(DocsCommand.Success, _app.Run("status"));
    }

    [Fact]
    public void Repeat_sync_touches_nothing_unless_forced()
    {
        _app.Restore(Core(), Jobs());
        Sync();
        var before = _app.Snapshot();

        Sync();
        Assert.Equal(before, _app.Snapshot());

        Sync("--force");
        Assert.Contains("4 written, 0 removed", _app.Console);
    }

    [Fact]
    public void Repairs_deleted_and_edited_guides()
    {
        _app.Restore(Core());
        Sync();
        File.Delete(Path.Combine(_app.Output, "JC.Core", "Setup.md"));
        _app.WriteOutput("JC.Core/Database-Setup.md", "edited");

        Assert.Equal(DocsCommand.SyncNeeded, _app.Run("status"));
        Assert.Contains("Missing  JC.Core/Setup.md", _app.Console);
        Assert.Contains("Edited   JC.Core/Database-Setup.md", _app.Console);

        Sync();
        Assert.Contains("2 written, 0 removed", _app.Console);
        Assert.Equal("db", _app.Read("JC.Core/Database-Setup.md"));
    }

    // Versions and the package graph

    [Fact]
    public void Follows_the_restored_version_up_and_down()
    {
        _app.Restore(Core("8.2.1"));
        Sync();

        _app.Restore(Core("8.2.2"));
        Assert.Equal(DocsCommand.SyncNeeded, _app.Run("status"));
        Assert.Contains("JC.Core 8.2.1 -> 8.2.2", _app.Console);
        Assert.Contains("Outdated JC.Core/Setup.md", _app.Console);
        Assert.DoesNotContain("Database-Setup.md", _app.Console);
        Sync();
        Assert.StartsWith("core 8.2.2", _app.Read("JC.Core/Setup.md"));

        _app.Restore(Core("8.2.1"));
        Sync();
        Assert.StartsWith("core 8.2.1", _app.Read("JC.Core/Setup.md"));
    }

    [Fact]
    public void Ignores_a_newer_version_that_is_only_in_the_cache()
    {
        _app.Restore(Core("8.2.2"));
        _app.Restore(Core("8.2.1"));
        Sync();

        Assert.StartsWith("core 8.2.1", _app.Read("JC.Core/Setup.md"));
        Assert.DoesNotContain("8.2.2", _app.Read("INDEX.md"));
    }

    [Fact]
    public void Downgrade_to_a_version_without_guides_removes_the_newer_ones()
    {
        _app.Restore(Core());
        Sync();
        _app.Restore(new TestPackage("JC.Core", "8.2.0", new() { ["README.md"] = "x" }));
        Sync();

        Assert.False(_app.Exists("JC.Core"));
        Assert.Contains("| JC.Core | 8.2.0 | Transitive | None in this version |", _app.Read("INDEX.md"));
        Assert.Equal(DocsCommand.Success, _app.Run("status"));
    }

    [Fact]
    public void Removes_only_the_guides_of_a_removed_package()
    {
        _app.Restore(Core(), Jobs());
        Sync();
        Assert.Contains("(../JC.BackgroundJobs/Setup.md#part)", _app.Read("JC.Core/Setup.md"));
        _app.WriteOutput("note.txt", "mine");

        _app.Restore(Core());
        Assert.Equal(DocsCommand.SyncNeeded, _app.Run("status"));
        Assert.Contains("Obsolete JC.BackgroundJobs/Setup.md", _app.Console);
        Assert.Contains("JC.BackgroundJobs 8.2.1: no longer used", _app.Console);
        Sync();

        Assert.False(_app.Exists("JC.BackgroundJobs"));
        Assert.True(_app.Exists("note.txt"));
        Assert.Contains("/blob/commit-8.2.1/Documentation/JC.BackgroundJobs/Setup.md#part", _app.Read("JC.Core/Setup.md"));
    }

    [Fact]
    public void A_direct_reference_that_becomes_transitive_stays()
    {
        _app.Restore(Core(isDirect: true), Jobs());
        Sync();
        Assert.Contains("| JC.Core | 8.2.1 | Direct |", _app.Read("INDEX.md"));

        _app.Restore(Core(), Jobs());
        Sync();
        Assert.Contains("| JC.Core | 8.2.1 | Transitive |", _app.Read("INDEX.md"));
        Assert.Contains("1 written, 0 removed", _app.Console);
    }

    [Fact]
    public void Index_points_to_parent_guides_and_readmes()
    {
        _app.Restore(Core(), MySql(), new TestPackage("JC.SqlServer.Hangfire", "8.2.0", new() { ["README.md"] = "hf" }));
        Sync();

        var index = _app.Read("INDEX.md");
        Assert.Contains("| JC.MySql | 8.2.3 | Direct | [Database-Setup](JC.Core/Database-Setup.md) (from JC.Core 8.2.1) |", index);
        Assert.Contains("[README](JC.SqlServer.Hangfire/README.md)", index);
        Assert.Equal("hf", _app.Read("JC.SqlServer.Hangfire/README.md"));
    }

    // Release notes

    private static TestPackage WithNotes(TestPackage package, params string[] versions)
    {
        package.Files["release-notes/README.md"] =
            string.Concat(versions.Select(v => $"| {v} | x |\n")) + "[8.2.0](Minor/v8.2.0.md) [setup](../JC.Core/Setup.md)";
        package.Files["release-notes/Minor/v8.2.0.md"] = "[policy](../../../README.md#policy)";
        return package;
    }

    [Fact]
    public void A_patch_to_one_package_brings_the_newest_release_notes()
    {
        _app.Restore(WithNotes(Core("8.2.5"), "8.2.5", "8.2.0"), WithNotes(Jobs("8.2.1"), "8.2.0"));
        Sync();
        Assert.Contains("These are from JC.Core 8.2.5", _app.Read("INDEX.md"));

        // A lower version than JC.Core, but released later
        _app.Restore(WithNotes(Core("8.2.5"), "8.2.5", "8.2.0"), WithNotes(Jobs("8.2.2"), "8.2.2", "8.2.5", "8.2.0"));
        Sync();
        Assert.Contains("These are from JC.BackgroundJobs 8.2.2", _app.Read("INDEX.md"));

        var notes = _app.Read("Release-Notes/README.md");
        Assert.StartsWith("| 8.2.2 |", notes);
        Assert.Contains("[8.2.0](Minor/v8.2.0.md) [setup](../JC.Core/Setup.md)", notes);
        Assert.Contains("/blob/commit-8.2.2/README.md#policy", _app.Read("Release-Notes/Minor/v8.2.0.md"));
        Assert.Equal(DocsCommand.Success, _app.Run("status"));
    }

    [Theory]
    [InlineData("8.2.3", "8.2.2", "8.2.0")] // Archived with a new release
    [InlineData("8.2.2", "8.2.2", "8.2.0")] // Another package reaching a number already used
    [InlineData("8.2.2", "8.2.0", "8.1.1")] // A patch to an older minor
    public void Archiving_old_releases_does_not_make_the_notes_look_older(params string[] releases)
    {
        _app.Restore(
            WithNotes(Core("8.2.2"), "8.2.2", "8.2.0", "7.1.1", "7.1.0", "7.0.0", "6.0.0"),
            WithNotes(Jobs("8.0.9"), releases));
        Sync();

        Assert.Contains("These are from JC.BackgroundJobs 8.0.9", _app.Read("INDEX.md"));
    }

    [Fact]
    public void Release_notes_do_not_replace_parent_guides_or_readmes()
    {
        _app.Restore(
            Core(),
            WithNotes(MySql(), "8.2.3"),
            new TestPackage("JC.SqlServer.Hangfire", "8.2.0", new() { ["README.md"] = "hf" }));
        Sync();

        Assert.Contains("| JC.MySql | 8.2.3 | Direct | [Database-Setup](JC.Core/Database-Setup.md)", _app.Read("INDEX.md"));
        Assert.Equal("hf", _app.Read("JC.SqlServer.Hangfire/README.md"));
        Assert.StartsWith("| 8.2.3 |", _app.Read("Release-Notes/README.md"));
    }

    [Fact]
    public void Packages_without_release_notes_have_none_listed()
    {
        _app.Restore(Core());
        Sync();

        Assert.False(_app.Exists("Release-Notes"));
        Assert.DoesNotContain("Release notes", _app.Read("INDEX.md"));
    }

    // Several versions of one package

    [Fact]
    public void Projects_on_different_versions_each_get_their_own_guides()
    {
        _app.RestoreProject("Api", Core("8.2.1"), Jobs("8.2.1"));
        _app.RestoreProject("Web", Core("8.2.2"), MySql());
        Sync();

        var index = _app.Read("INDEX.md");
        Assert.Contains("| JC.Core | 8.2.1 | Api (net10.0) |", index);
        Assert.Contains("| JC.Core | 8.2.2 | Web (net10.0) |", index);
        Assert.Contains("[Database-Setup](JC.Core/8.2.2/Database-Setup.md) (from JC.Core 8.2.2)", index);
        Assert.Contains("(../JC.Core/8.2.1/Setup.md)", _app.Read("JC.BackgroundJobs/Setup.md"));
        Assert.Contains("(../../JC.BackgroundJobs/Setup.md#part)", _app.Read("JC.Core/8.2.1/Setup.md"));
        // Web has no JC.BackgroundJobs, and Api's copy is for another version of JC.Core
        Assert.Contains("/blob/commit-8.2.2/Documentation/JC.BackgroundJobs/Setup.md#part", _app.Read("JC.Core/8.2.2/Setup.md"));
    }

    [Fact]
    public void An_ambiguous_link_goes_to_the_index()
    {
        _app.RestoreProject("Api", Core("8.2.1"), Jobs());
        _app.RestoreProject("Web", Core("8.2.2"), Jobs());
        Sync();

        Assert.Contains("[core](../INDEX.md)", _app.Read("JC.BackgroundJobs/Setup.md"));
    }

    [Fact]
    public void Version_folders_come_and_go_as_versions_diverge()
    {
        _app.RestoreProject("Api", Core("8.2.1"));
        _app.RestoreProject("Web", Core("8.2.1"));
        Sync();
        Assert.True(_app.Exists("JC.Core/Setup.md"));

        _app.RestoreProject("Web", Core("8.2.2"));
        Sync();
        Assert.False(_app.Exists("JC.Core/Setup.md"));
        Assert.True(_app.Exists("JC.Core/8.2.1/Setup.md") && _app.Exists("JC.Core/8.2.2/Setup.md"));

        _app.RestoreProject("Api", Core("8.2.2"));
        Sync();
        Assert.True(_app.Exists("JC.Core/Setup.md"));
        Assert.False(_app.Exists("JC.Core/8.2.1") || _app.Exists("JC.Core/8.2.2"));
    }

    [Fact]
    public void One_project_can_use_different_versions_per_framework()
    {
        _app.RestoreProject("App", ["net10.0", "net11.0"], (Core("8.2.1"), "net10.0"), (Core("8.2.2"), "net11.0"));
        Sync();

        Assert.Contains("| JC.Core | 8.2.1 | App (net10.0) |", _app.Read("INDEX.md"));
        Assert.Contains("| JC.Core | 8.2.2 | App (net11.0) |", _app.Read("INDEX.md"));
    }

    // Selection

    [Fact]
    public void A_different_selection_stops_rather_than_pruning()
    {
        _app.RestoreProject("Api", Core());
        _app.RestoreProject("Web", Jobs());
        Sync();

        Assert.Equal(DocsCommand.Failure, _app.Run("sync", "--project", "Api/Api.csproj"));
        Assert.Contains("generated for App.slnx", _app.Console);
        Assert.True(_app.Exists("JC.BackgroundJobs/Setup.md"));

        Sync("--solution", "App.slnx");
        Assert.Equal(DocsCommand.Success, _app.Run("clean"));
        Sync("--project", "Api/Api.csproj");
        Assert.False(_app.Exists("JC.BackgroundJobs"));
    }

    [Fact]
    public void Asks_for_a_choice_between_solutions()
    {
        _app.Restore(Core());
        File.WriteAllText(Path.Combine(_app.Root, "Other.sln"), "");

        Assert.Equal(DocsCommand.Failure, _app.Run("sync"));
        Assert.Contains("--solution", _app.Console);
        Sync("--solution", "App.slnx");
    }

    [Theory]
    [InlineData("nonsense")]
    [InlineData("status", "--force")]
    [InlineData("clean", "--project", "x")]
    [InlineData("sync", "--project")]
    [InlineData("sync", "--project", "x", "--solution", "y")]
    [InlineData("sync", "--project", "App.slnx")]
    [InlineData("sync", "--solution", "missing.sln")]
    public void Rejects_bad_arguments(params string[] args)
    {
        _app.Restore(Core());

        Assert.Equal(DocsCommand.Failure, _app.Run(args));
        Assert.False(Directory.Exists(_app.Output));
    }

    // Clean

    [Fact]
    public void Clean_removes_only_generated_files_and_needs_no_restore()
    {
        _app.Restore(Core());
        Sync();
        _app.WriteOutput("JC.Core/note.txt", "mine");
        File.Delete(_app.AssetsPath());

        Assert.Equal(DocsCommand.Success, _app.Run("clean"));
        Assert.Equal(["note.txt"], Directory.GetFiles(_app.Output, "*", SearchOption.AllDirectories).Select(Path.GetFileName));
    }

    [Fact]
    public void Clean_removes_the_folder_when_nothing_else_is_in_it()
    {
        _app.Restore(Core());
        Sync();

        Assert.Equal(DocsCommand.Success, _app.Run("clean"));
        Assert.False(Directory.Exists(_app.Output));
        Assert.Equal(DocsCommand.Success, _app.Run("clean"));
        Assert.Contains("Nothing to clean", _app.Console);
    }

    // Ownership

    [Theory]
    [InlineData(null)]
    [InlineData("{x")]
    [InlineData("{}")]
    [InlineData("""{"schemaVersion":99,"generator":"JC.CLI","selection":"App.slnx","packages":[],"files":[]}""")]
    [InlineData("""{"schemaVersion":1,"generator":"JC.CLI","selection":"App.slnx","packages":[],"files":[{"path":null}]}""")]
    [InlineData("""{"schemaVersion":1,"generator":"JC.CLI","selection":"App.slnx","packages":[],"files":[{"path":"../../App.slnx","sha256":""}]}""")]
    public void Refuses_a_folder_it_cannot_prove_it_owns(string? manifest)
    {
        _app.Restore(Core());
        _app.WriteOutput("INDEX.md", "mine");
        if (manifest is not null)
            _app.WriteOutput("manifest.json", manifest);

        foreach (var command in new string[][] { ["status"], ["sync"], ["sync", "--force"], ["clean"] })
            Assert.Equal(DocsCommand.Failure, _app.Run(command));
        Assert.Equal("mine", _app.Read("INDEX.md"));
        Assert.True(File.Exists(Path.Combine(_app.Root, "App.slnx")));
    }

    [Theory]
    [InlineData("JC.BackgroundJobs/Setup.md")]
    [InlineData("JC.BackgroundJobs/Setup.md.jc-new")]
    public void Refuses_to_overwrite_a_file_it_did_not_write(string path)
    {
        _app.Restore(Core());
        Sync();
        _app.WriteOutput(path, "mine");
        _app.Restore(Core(), Jobs());

        Assert.Equal(DocsCommand.SyncNeeded, _app.Run("status"));
        Assert.Contains($"Conflict {path}", _app.Console);
        Assert.Equal(DocsCommand.Failure, _app.Run("sync", "--force"));
        Assert.Equal("mine", _app.Read(path));
    }

    [Fact]
    public void Refuses_to_write_or_delete_through_a_linked_folder()
    {
        _app.Restore(Core());
        Sync();
        var outside = Directory.CreateDirectory(Path.Combine(_app.Root, "outside")).FullName;
        File.WriteAllText(Path.Combine(outside, "Setup.md"), "mine");
        var linked = Path.Combine(_app.Output, "JC.Core");
        Directory.Delete(linked, recursive: true);
        Link(linked, outside);

        Assert.Equal(DocsCommand.Failure, _app.Run("sync"));
        Assert.Equal(DocsCommand.Failure, _app.Run("clean"));
        Assert.Equal("mine", File.ReadAllText(Path.Combine(outside, "Setup.md")));
        Directory.Delete(linked);
    }

    // Failures

    [Fact]
    public void Unusable_restore_data_keeps_the_previous_output()
    {
        _app.Restore(Core());
        Sync();
        var before = _app.Snapshot();

        File.WriteAllText(_app.AssetsPath(), "{x");
        Assert.Equal(DocsCommand.Failure, _app.Run("sync"));
        Assert.Contains("could not be read", _app.Console);

        File.Delete(_app.AssetsPath());
        Assert.Equal(DocsCommand.Failure, _app.Run("sync"));
        Assert.Contains("has not been restored", _app.Console);

        _app.Restore(Core("8.2.2"));
        Directory.Delete(Path.Combine(_app.Cache, "JC.Core", "8.2.2"), recursive: true);
        Assert.Equal(DocsCommand.Failure, _app.Run("sync"));
        Assert.Contains("missing from the NuGet package folder", _app.Console);

        Assert.Equal(before, _app.Snapshot());
    }

    [Fact]
    public void A_failure_while_staging_keeps_the_old_guides_and_can_be_repeated()
    {
        _app.Restore(Core("8.2.1"));
        Sync();

        // A file where a folder is needed
        _app.Restore(Core("8.2.2"), Jobs());
        _app.WriteOutput("JC.BackgroundJobs", "mine");

        Assert.Equal(DocsCommand.Failure, _app.Run("sync"));
        Assert.StartsWith("core 8.2.1", _app.Read("JC.Core/Setup.md"));
        Assert.Contains("| JC.Core | 8.2.1 |", _app.Read("INDEX.md"));
        Assert.Equal("mine", _app.Read("JC.BackgroundJobs"));

        File.Delete(Path.Combine(_app.Output, "JC.BackgroundJobs"));
        AssertRecovers();
    }

    [Fact]
    public void A_first_sync_that_was_interrupted_can_be_repeated()
    {
        _app.Restore(Core());
        _app.WriteOutput("manifest.json.jc-new", "{x");

        AssertRecovers();
    }

    [Fact]
    public void A_failure_while_replacing_leaves_no_index_and_can_be_repeated()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Open files only block replacement on Windows.");
        _app.Restore(Core("8.2.1"));
        Sync();
        _app.Restore(Core("8.2.2"));

        using (File.Open(Path.Combine(_app.Output, "JC.Core", "Setup.md"), FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.Equal(DocsCommand.Failure, _app.Run("sync"));

        Assert.False(_app.Exists("INDEX.md"));
        Assert.Equal(DocsCommand.SyncNeeded, _app.Run("status"));
        AssertRecovers();
    }

    [Fact]
    public async Task Concurrent_syncs_do_not_interfere()
    {
        _app.Restore(Core(), Jobs());

        var runs = Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
            new DocsCommand(_app.Root, TextWriter.Null, TextWriter.Null).Run(["docs", "sync", "--force"])));

        Assert.All(await Task.WhenAll(runs), code => Assert.Equal(DocsCommand.Success, code));
        AssertRecovers();
    }

    private void AssertRecovers()
    {
        Sync();
        Assert.Equal(DocsCommand.Success, _app.Run("status"));
        Assert.DoesNotContain(
            Directory.GetFiles(_app.Output, "*", SearchOption.AllDirectories),
            f => f.EndsWith(".jc-new", StringComparison.Ordinal));
    }

    private static void Link(string path, string target)
    {
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(path, target);
            return;
        }

        // A junction, because symbolic links need extra rights on Windows
        using var process = Process.Start(new ProcessStartInfo("cmd", $"/c mklink /J \"{path}\" \"{target}\"") { RedirectStandardOutput = true })!;
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }

    public void Dispose() => _app.Dispose();
}
