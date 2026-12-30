# .NET 10 / .NET 11 upgrade: proposal

> **Status:** implemented and published to the local feed on 2026-12-04, with CAP.SSO 2.0.0. Not yet committed. Section 11 records what differed from the plan.
> **Owner:** John · **Drafted by:** Claude · **Date:** 2026-12-04

.NET 9 is out of support. This document proposes moving every package in the suite from `net9.0` to `net10.0` and `net11.0` together, moving JC.MySql to the maintained successor of Pomelo, moving every package version into `Directory.Packages.props`, and releasing the result as suite version **8.0.0**.

All package versions below were read from nuget.org on 2026-12-04, not from memory.

---

## 0. How to read this

- **Decided.** Settled in conversation on 2026-12-04. Not reopened here.
- **Proposed.** Claude's recommendation, with the reasoning. Open to change.
- **Open.** A choice that changes the work and needs John's call. None remain.

---

## 1. Decided

1. Every package targets `net10.0;net11.0`. `net9.0` is dropped.
2. JC.MySql moves from `Pomelo.EntityFrameworkCore.MySql` to **`Microting.EntityFrameworkCore.MySql`** (section 5). Pomelo's own repository is marked as moved and names this package as its successor for EF Core 10 and later.
3. Every package version lives in `Directory.Packages.props`, and every `VersionOverride` is removed (section 3.2).
4. This is a .NET migration, not a dependency refresh. Third-party packages stay at their current versions unless the new targets need a newer one (section 4). Major bumps (MailKit 5, HtmlSanitizer 11, Microsoft.Data.SqlClient 8) are deferred.
5. CAP.SSO, in the Admin-Portal repository, gets the same two targets and is released as **2.0.0** (section 7).
6. Every package is released as **8.0.0**. Removing a target framework is breaking for any consumer still on net9, and under the [suite versioning policy](../../README.md#versioning-strategy) a major bump in one package moves them all.
7. JC.SqlServer.Hangfire gets its `Microsoft.Data.SqlClient` reference back (section 6).
8. Testing consuming applications against the new packages is out of scope. That happens separately, when each application upgrades. This work ends at the packages: they build and pack correctly for both targets.

---

## 2. Correction: what `Directory.Packages.props` does

The `VersionOverride` pattern came from the belief that a package listed in `Directory.Packages.props` is added to every project. It isn't.

| File | Item | Effect |
|---|---|---|
| `Directory.Packages.props` | `<PackageVersion>` | Sets the version used **if** a project references the package. Adds nothing on its own. |
| `Directory.Build.props` | `<PackageReference>` | Adds the package to **every** project. |
| `Directory.Packages.props` | `<GlobalPackageReference>` | Adds the package to every project. Not used here. |

The repository confirms this. `Microsoft.Data.SqlClient` has a `PackageVersion` entry today, but no project references it. JC.SqlServer.Hangfire's restore output lists it only under `centralPackageVersions`, not in the dependency graph, and the published `JC.SqlServer.Hangfire.7.1.0.nupkg` doesn't depend on it.

So a package goes into a project, and into that project's nuspec, only through a `<PackageReference>` in its own csproj. Listing every version centrally changes nothing about what each package depends on.

---

## 3. Build changes

### 3.1 Target frameworks

`Directory.Build.props` changes `<TargetFramework>net9.0</TargetFramework>` to `<TargetFrameworks>net10.0;net11.0</TargetFrameworks>`. No csproj sets its own target framework, so this one line covers the suite. Each project builds twice, and each package ships `lib/net10.0` and `lib/net11.0`.

`global.json` already rolls forward to the latest installed major version, so SDK 11.0.100 builds both targets.

### 3.2 `Directory.Packages.props`

Every version moves here, in three groups:

1. **Shared:** packages with one version for both targets.
2. **net10.0:** framework-aligned packages at their 10.x version.
3. **net11.0:** the same packages at their 11.x version.

In every csproj, `<PackageReference Include="X" VersionOverride="..." />` (or `versionOverride`, which some files use) becomes `<PackageReference Include="X" />`.

Proposed file:

```xml
<Project>
  <PropertyGroup>
    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
  </PropertyGroup>

  <!-- Internal JC packages: used only when UseLocalProjectReferences is false -->
  <ItemGroup>
    <PackageVersion Include="JC.Core" Version="8.0.0" />
    <PackageVersion Include="JC.Communication" Version="8.0.0" />
    <PackageVersion Include="JC.FileStorage" Version="8.0.0" />
    <PackageVersion Include="JC.Identity.Shared" Version="8.0.0" />
    <PackageVersion Include="JC.Identity.Shared.Web" Version="8.0.0" />
    <PackageVersion Include="JC.Web" Version="8.0.0" />
    <PackageVersion Include="CAP.SSO" Version="1.0.3" /> <!-- 2.0.0 once published, section 7 -->
  </ItemGroup>

  <!-- Third-party: one version for both targets -->
  <ItemGroup>
    <PackageVersion Include="AngleSharp" Version="1.7.1" />
    <PackageVersion Include="AspNetCore.HealthChecks.MySql" Version="9.0.0" />
    <PackageVersion Include="AspNetCore.HealthChecks.SqlServer" Version="9.0.0" />
    <PackageVersion Include="DiffPlex" Version="1.7.2" />
    <PackageVersion Include="Flurl.Http" Version="4.0.2" />
    <PackageVersion Include="Hangfire.AspNetCore" Version="1.8.24" />
    <PackageVersion Include="Hangfire.Core" Version="1.8.24" />
    <PackageVersion Include="Hangfire.SqlServer" Version="1.8.24" />
    <PackageVersion Include="HtmlSanitizer" Version="9.2.995" />
    <PackageVersion Include="MailKit" Version="4.17.0" />
    <PackageVersion Include="Markdig" Version="1.3.2" />
    <PackageVersion Include="Microsoft.Data.SqlClient" Version="7.0.2" />
    <PackageVersion Include="Microsoft.Identity.Client" Version="4.87.0" />
    <PackageVersion Include="OpenIddict.Client.AspNetCore" Version="7.10.1" />
    <PackageVersion Include="OpenIddict.Client.DataProtection" Version="7.10.1" />
    <PackageVersion Include="OpenIddict.Client.SystemNetHttp" Version="7.10.1" />
    <PackageVersion Include="QRCoder" Version="1.8.0" />
    <PackageVersion Include="UAParser" Version="3.1.47" />
  </ItemGroup>

  <ItemGroup Condition="'$(TargetFramework)' == 'net10.0'">
    <PackageVersion Include="Microsoft.AspNetCore.Identity.EntityFrameworkCore" Version="10.0.15" />
    <PackageVersion Include="Microsoft.EntityFrameworkCore" Version="10.0.15" />
    <PackageVersion Include="Microsoft.EntityFrameworkCore.Relational" Version="10.0.15" />
    <PackageVersion Include="Microsoft.EntityFrameworkCore.SqlServer" Version="10.0.15" />
    <PackageVersion Include="Microsoft.Extensions.Configuration.Abstractions" Version="10.0.15" />
    <PackageVersion Include="Microsoft.Extensions.Hosting.Abstractions" Version="10.0.15" />
    <PackageVersion Include="Microting.EntityFrameworkCore.MySql" Version="10.0.14" />
  </ItemGroup>

  <ItemGroup Condition="'$(TargetFramework)' == 'net11.0'">
    <PackageVersion Include="Microsoft.AspNetCore.Identity.EntityFrameworkCore" Version="11.0.0" />
    <PackageVersion Include="Microsoft.EntityFrameworkCore" Version="11.0.0" />
    <PackageVersion Include="Microsoft.EntityFrameworkCore.Relational" Version="11.0.0" />
    <PackageVersion Include="Microsoft.EntityFrameworkCore.SqlServer" Version="11.0.0" />
    <PackageVersion Include="Microsoft.Extensions.Configuration.Abstractions" Version="11.0.0" />
    <PackageVersion Include="Microsoft.Extensions.Hosting.Abstractions" Version="11.0.0" />
    <PackageVersion Include="Microting.EntityFrameworkCore.MySql" Version="11.0.0" />
  </ItemGroup>
</Project>
```

Notes:

- **Internal versions.** The `JC.*` entries only matter when `UseLocalProjectReferences` is false, which is the case when a package is built from its published dependencies. Today these are pinned in five csproj files, all at 7.1.0, while JC.Core is pinned centrally. Centralising them means a suite release changes one file.
- **CAP.SSO stays at 1.0.3** while the suite is upgraded, because 2.0.0 doesn't exist yet and restore would fail. JC.CAP still builds for both targets against 1.0.3: a net9 library is usable from net10 and net11; CAP.SSO's `JC.Identity.Shared >= 7.1.0` is met by the local 8.0.0 project reference; and its `OpenIddict.Abstractions >= 7.6.1` is met by the 7.10.1 that OpenIddict.Client brings in. The line moves to 2.0.0 before JC.CAP is published (section 7).
- **JC.CAP can't stay on net9.** It takes JC.Identity.Shared and JC.Identity.Shared.Web as local project references, and once those target only net10/net11, a net9 JC.CAP fails to restore (NU1201).
- **Conditions on the target framework, to verify at build time.** MSBuild sets `TargetFramework` before it reads `Directory.Packages.props` in each per-framework build, so the conditions should apply. This is the documented approach for multi-targeting with central package management. Restore will confirm it.
- **The Microting entries are deliberately in the per-framework groups.** 10.0.14 targets only net10.0 and 11.0.0 only net11.0, each with a tight EF Core range, like the EF packages themselves.

### 3.3 Language version

Each target uses its SDK's default C# version, which is C# 14 for net10 and C# 15 for net11. Code using a C# 15 feature would build for net11 and fail for net10. The build catches that, so no `LangVersion` pin is proposed.

---

## 4. Third-party packages

Per decision 4, versions stay as they are, with one exception.

| Package | Current | Proposed | Why |
|---|---|---|---|
| OpenIddict.Client.AspNetCore / .DataProtection / .SystemNetHttp | 7.6.1 | **7.10.1** | 7.6.1 has no `net11.0` build. The net11 build of JC.CAP would fall back to the net10 build and bring in 10.x copies of `Microsoft.AspNetCore.DataProtection` and `Microsoft.Extensions.Http.Polly`. 7.10.1, the same major version, has a `net11.0` build with 11.x dependencies. |
| Everything else in section 3.2 | unchanged | unchanged | Each targets net8.0 or netstandard2.0 or later, which run on both new targets. |

Newer versions within the current major version exist for Hangfire (1.8.25), MailKit (4.18.2), Microsoft.Identity.Client (4.93.0), AngleSharp (1.11.0), HtmlSanitizer (9.2.1039), Markdig (1.6.0), DiffPlex (1.9.0) and QRCoder (1.9.0). They're left for a separate update.

---

## 5. JC.MySql: Pomelo to the Microting fork

**What the package is.** `Microting.EntityFrameworkCore.MySql` continues the Pomelo codebase. Pomelo's README is marked as moved to `microting/Pomelo.EntityFrameworkCore.MySql`, and says "For EF.Core 10 and later, use Microting.EntityFrameworkCore.MySql". The package lists the original Pomelo authors, is MIT-licensed, and has about 2.07 million downloads.

**What was checked in the package itself:**

| | net10.0 | net11.0 |
|---|---|---|
| Version | 10.0.14, stable | 11.0.0, stable |
| EF Core Relational | `[10.0.14, 10.0.999]` | `[11.0.0, 11.0.999]` |
| ADO.NET driver | MySqlConnector 2.6.2 | MySqlConnector **3.0.0** |

`UseMySql(string, ServerVersion, Action<MySqlDbContextOptionsBuilder>)`, `ServerVersion`, `Microsoft.EntityFrameworkCore.Infrastructure.MySqlDbContextOptionsBuilder` and `Microsoft.EntityFrameworkCore.Metadata.MySqlValueGenerationStrategy` all keep Pomelo's names and namespaces.

**What this means.**

- **JC.MySql's source doesn't change.** `Extension.cs` compiles as it is, and its public API, including the `mySqlOptions` callback type, is unchanged. The only code change is the package reference.
- **Consumers' existing migrations still compile**, because they reference the same types and the same `MySql:` annotation keys.
- **Text changes only:** the csproj description and tags, JC.MySql's README, and `Database-Setup.md` name Pomelo, and should name the Microting package and say why.
- **No preview dependency**, so nothing needs a prerelease version or a suppressed warning.

**Notes for consumers.** Testing these is out of scope (decision 8). They go in the v8.0.0 release notes as things to check when an application upgrades:

1. **The health check on net11.** `AspNetCore.HealthChecks.MySql` 9.0.0 was built against MySqlConnector 2.x, and on net11 it runs against 3.0.0.
2. **MySqlConnector 3.0 behaviour.** Any changed defaults (connection-string keywords, type handling) apply to every net11 application.
3. **The model on an existing database.** After upgrading, `dotnet ef migrations add` should produce an empty migration.

---

## 6. JC.SqlServer.Hangfire: the missing SqlClient reference

Commit `c1e2b4f` (March 2026, a patch release) added `<PackageReference Include="Microsoft.Data.SqlClient" />` to JC.SqlServer.Hangfire, to fix a runtime failure in applications using Hangfire. Commit `57db8a4` ("Working on JC.CAP", 2026-09-03) removed that reference and left the `PackageVersion` entry behind. Because of section 2, the leftover entry does nothing.

So the published JC.SqlServer.Hangfire 7.x has lost the fix. An application that also uses JC.SqlServer gets SqlClient through EF Core SqlServer, which hides the problem. One using Hangfire without JC.SqlServer would hit it again.

**Decided:** restore `<PackageReference Include="Microsoft.Data.SqlClient" />` in JC.SqlServer.Hangfire's csproj. Its version, 7.0.2, stays in `Directory.Packages.props`.

---

## 7. Release order

Inside this repository, project references (`UseLocalProjectReferences`) mean the suite builds without anything being published first. The exception is JC.CAP, which takes CAP.SSO as a package, and CAP.SSO in turn depends on the **JC.Identity.Shared** package.

1. Build and test the whole suite for both targets.
2. Publish **JC.Core 8.0.0**, then **JC.Identity.Shared 8.0.0**.
3. In Admin-Portal: retarget **CAP.SSO** to `net10.0;net11.0`, move it to JC.Identity.Shared 8.0.0 and OpenIddict.Abstractions 7.10.1, and publish **2.0.0**.
4. Publish the rest of the suite at 8.0.0, except JC.CAP.
5. Move `CAP.SSO` to 2.0.0 in `Directory.Packages.props`, rebuild JC.CAP, and publish it.

---

## 8. Code and documentation

**Code.** Beyond the csproj changes, the only expected code changes are whatever the EF Core 10/11 and ASP.NET Core 10/11 breaking changes force. Building both targets shows the compile-time ones. Behaviour changes don't show up in a build, so the published breaking-change lists need reading against what the suite uses. A fix that differs between the targets goes behind `#if NET11_0_OR_GREATER`. Each such case is reported, not fixed silently.

**Documentation.**
- The root `README.md` says ".NET 9" in three places, and `Documentation-Writing-Guide.md` in one.
- Every package README and `Setup.md` that names the .NET 9 SDK.
- JC.MySql's README, csproj description and tags, and `Database-Setup.md` (section 5).
- A new `Documentation/Release-Notes/v8.0.0.md`, following `v7.0.0.md`. It records the framework change, the MySQL provider change and its consumer notes (section 5), the OpenIddict bump, and the restored SqlClient reference.

---

## 9. Verification

- `dotnet build` of the solution, both targets, with no new warnings. The XML documentation's `cref` warnings count, as today.
- Pack every project. Check each `.nupkg` has `lib/net10.0` and `lib/net11.0`, and per-target dependency groups with the expected versions: EF 10.x under net10.0, 11.x under net11.0.
- Check the packed nuspecs list exactly the dependencies they list today, with two expected differences: SqlClient for JC.SqlServer.Hangfire, and the Microting package for JC.MySql. This confirms centralising versions changed no package's dependencies.
- A review of the EF Core and ASP.NET Core 10 and 11 breaking-change lists against the suite (section 8).

Runtime testing in consuming applications is out of scope (decision 8).

---

## 11. Implementation notes

- **README packing.** Every csproj packed its README with `<None Update="README.md" ...>`, relying on the SDK's default globs. Pack runs in the multi-target outer build, where those globs don't apply, so every package failed with NU5039. All 17 now use `Include`, and the comment above it says why.
- **Pruned dependencies on net11.** .NET 11's base runtime ships `Microsoft.Extensions.Configuration.Abstractions` and `Microsoft.Extensions.Hosting.Abstractions`, so the SDK drops them from the net11 dependency groups of JC.Core and JC.BackgroundJobs. The net10 groups keep them. This is expected.
- **Nuspec comparison against the 7.x baseline.** Same package IDs in every package, apart from the two intended changes (Microting for Pomelo, SqlClient restored). Framework-aligned versions are 10.0.15 / 11.0.0, and third-party versions are unchanged apart from OpenIddict 7.10.1.
- **NuGet vulnerability advisories on transitive dependencies.** These are unchanged in kind from 7.x and out of scope under decision 4:
  - `Newtonsoft.Json` 11.0.1, via Hangfire (JC.BackgroundJobs, JC.SqlServer.Hangfire).
  - `System.Security.Cryptography.Pkcs` 10.0.0, via MailKit (JC.Communication, JC.Communication.Web).
  - `System.Security.Cryptography.Pkcs` 9.0.13, via the restored `Microsoft.Data.SqlClient` 7.0.2 (JC.SqlServer.Hangfire, net10).

  The MySqlConnector advisory and JC.CAP's Pkcs/Xml advisories from 7.x are gone.
