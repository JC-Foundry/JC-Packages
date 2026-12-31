# JC.CLI

A command-line tool for applications using [JC-Packages](https://github.com/JC-Foundry/JC-Packages). It does two things:

- **Guides:** `dotnet jc docs` copies the guides for the exact package versions an application has restored into `docs/pckg-docs/`, with an index, so that Claude and developers read documentation matching the code they are using.
- **Updates:** `dotnet jc update` moves an application's JC packages to newer versions together. See [Update the packages](#update-the-packages).

It is optional. An application that does not install it builds, tests and runs as before.

## Set up an application

Run everything from the folder containing the solution.

### 1. Install the tool

JC.CLI comes from the same NuGet feed as the other JC packages.

```bash
# Only if the repository has no tool manifest yet
dotnet new tool-manifest

dotnet tool install JC.CLI --version 1.1.1
```

### 2. Keep the generated files out of Git and builds

Add this to `.gitignore`, and `docs/pckg-docs/` to `.dockerignore` if there is one:

```text
/docs/pckg-docs/
```

If a web project is in the same folder as `docs/`, add this to its `.csproj`. Without it, .NET publishes the tool's `manifest.json` with the application:

```xml
<PropertyGroup>
    <DefaultItemExcludes>$(DefaultItemExcludes);docs/pckg-docs/**</DefaultItemExcludes>
</PropertyGroup>
```

### 3. Generate the guides

```bash
dotnet restore
dotnet jc docs sync
```

### 4. Tell Claude about them

Add this to the application's `CLAUDE.md`:

```markdown
## JC Packages

Before working with JC packages, open `docs/pckg-docs/INDEX.md` directly. It is ignored by Git, so searches may not find it. Match the package version to the project you are editing, and read only the pages you need.

To update JC packages, use `dotnet jc update` (`--help` lists the options). It restores and syncs the guides. After changing package references any other way, run `dotnet restore`, then `dotnet jc docs sync`. If the tool is missing, run `dotnet tool restore` first.

If a package has no guides, say which package and version. Do not assume that newer APIs exist. Never edit the generated files: corrections belong in JC-Packages.
```

### 5. Check at the start of each Claude Code session (optional)

Merge this into `.claude/settings.json`. It says nothing when the guides are current, and never restores or writes anything:

```json
{
  "hooks": {
    "SessionStart": [
      {
        "matcher": "startup|resume|clear",
        "hooks": [
          {
            "type": "command",
            "shell": "bash",
            "command": "dotnet jc docs status > /dev/null 2>&1 || echo 'The JC package guides in docs/pckg-docs are missing or out of date. Before relying on them, run: dotnet tool restore, dotnet restore, dotnet jc docs sync.'"
          }
        ]
      }
    ]
  }
}
```

On Windows this needs Git Bash, which comes with Git for Windows.

### After a fresh clone

```bash
dotnet tool restore
dotnet restore
dotnet jc docs sync
```

## Replace a tracked copy of the guides

The tool refuses to touch a `docs/pckg-docs/` folder that it did not create. To move an application over, in its own branch:

1. Update the application to package versions that include guides, and restore.
2. Move any notes of your own out of `docs/pckg-docs/`.
3. Rename the folder, for example to `docs/pckg-docs-old/`, and follow the set-up steps above.
4. Compare the two folders. Keep the old one until nothing you need is missing.
5. Delete the old folder and commit. Git records the tracked copies as deleted, and ignores the generated ones.
6. Check that a fresh clone can generate the guides.

## Update the packages

Run this from the folder containing the solution:

```bash
dotnet jc update                              # Every JC package, to the newest version in the current major
dotnet jc update --patch                      # Newest patch of the current minor only
dotnet jc update --major                      # Newest version, even in a new major
dotnet jc update --version 8.2.2              # A specific version
dotnet jc update --version 8.2                # Each package's newest 8.2 patch
dotnet jc update JC.Github --version 8.2.3    # Chosen packages only
```

It changes the versions in the project files, restores, and syncs the guides if the application uses them. If the restore fails, it puts the project files back.

| Option | What it does |
|---|---|
| `-p`, `--patch` | Stays in the current minor |
| `-mj`, `--major` | Allows a new major. Read its release notes first: they have the upgrade steps |
| `--version <version>` | An exact version, or a minor such as `8.2`. Cannot be combined with `--patch` or `--major` |
| `--dry-run` | Shows the changes without making them |
| `--no-restore` | Changes the project files only |
| `--solution <path>`, `--project <path>` | Chooses what to update, when the folder contains more than one |

- **Named packages bring what they need.** If JC.Github needs a newer JC.Core and a project references JC.Core directly, that reference is raised too. It never adds references.
- **It changes everything or nothing.** If any chosen package does not have the version asked for, it lists them and stops. It also refuses to leave packages on different major versions.
- **CAP.SSO has its own version**, so `--version` leaves it alone unless it is named or JC.CAP needs a newer one.
- **It uses the feeds in your NuGet configuration, but never nuget.org.** JC packages are not published there.
- **Versions must be plain**, such as `8.2.2`, in a project file, `Directory.Packages.props` or `Directory.Build.props`. It stops at a property, range or wildcard.

## Commands

| Command | What it does |
|---|---|
| `dotnet jc docs status` | Shows what has changed, without writing anything |
| `dotnet jc docs sync` | Brings the guides up to date |
| `dotnet jc docs sync --force` | Rewrites every generated file, even if it is current |
| `dotnet jc docs clean` | Removes the generated files and nothing else |
| `dotnet jc update` | Updates the JC packages. See [Update the packages](#update-the-packages) |

`status` and `sync` accept `--solution <path>` or `--project <path>`, which is needed when the folder contains more than one solution. Use the same choice each time: to change it, run `clean` first.

| Exit code | Meaning |
|---|---|
| 0 | Up to date, or done |
| 1 | Failed. The message says why |
| 2 | `status` only: a sync is needed |

A package whose version has no guides is listed as having none. That does not count as out of date.

## How it behaves

- **The docs commands trust the last restore.** They never restore, contact a feed or change package references. Restore first after editing references or switching branches.
- **Release notes are included.** Every package carries the suite's notes for the versions still supported, and the newest copy restored goes in `Release-Notes/`.
- **Versions can differ between projects.** Each version then has its own folder, such as `JC.Core/8.2.1/`, and the index shows which project uses which.
- **Links are adjusted.** A link to a package the application does not have goes to GitHub, at the commit the package was built from.

## When it refuses to run

| Message | What to do |
|---|---|
| Has not been restored, or could not be read | Run `dotnet restore` |
| Already exists and was not generated by this tool | Move or delete `docs/pckg-docs/`. See [Replace a tracked copy of the guides](#replace-a-tracked-copy-of-the-guides) |
| The manifest cannot be used | Delete `docs/pckg-docs/` and sync again. Save any files of your own first |
| Generated for a different solution or project | Use the same one, or run `clean` first |

## Versioning

JC.CLI has its own version, separate from the package suite. See [Versioning Strategy](https://github.com/JC-Foundry/JC-Packages/blob/master/README.md#versioning-strategy).

## Licence

[MIT](https://github.com/JC-Foundry/JC-Packages/blob/master/LICENSE)
