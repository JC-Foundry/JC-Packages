# Release notes

Release notes for JC-Packages **major** versions. Each major release introduces breaking changes and includes a migration guide.
See minor and patch releases below.

| Version | Status | Date | Summary |
|---------|--------|------|---------|
| [v8.0.0](v8.0.0.md) | Supported | 4 December 2026 | Every package retargeted from net9.0 to net10.0 and net11.0; JC.MySql moves from Pomelo to Microting.EntityFrameworkCore.MySql, its successor, with no API change; JC.SqlServer.Hangfire references `Microsoft.Data.SqlClient` again |
| [v7.0.0](../Archive/Release-Notes/v7.0.0.md) | Unsupported | 25 August 2026 | JC.Identity.Shared updated with new IdentityMiddlewareOptions implementation. Adds the ability to create rule sets so that Identity Middleware fires on specific configured rule sets matching a condition. |
| [v6.0.0](../Archive/Release-Notes/v6.0.0.md) | Unsupported | 11 August 2026 | New JC.Tenancy, JC.Identity.Shared and JC.Identity.Shared.Web packages; tenant filtering becomes opt-in per DbContext; UI framework abstraction and SEO in JC.Web; email attachments |
| [v5.0.0](../Archive/Release-Notes/v5.0.0.md) | Unsupported | 17 July 2026 | `IMultiTenancy` and `Tenant` move from JC.Identity to JC.Core, so any package can be tenant-scoped; new JC.FileStorage and JC.FileStorage.Web packages |
| [v4.0.0](../Archive/Release-Notes/v4.0.0.md) | Unsupported | 4 July 2026 | Multi-DbContext support in the repository layer; context-aware background jobs |

| Status | Meaning |
|--------|---------|
| Supported | The current major version. Receives features, fixes and security updates |
| Retired | Superseded, but its .NET versions and dependencies are still supported. Receives security updates only, such as when a dependency has a known vulnerability |
| Unsupported | End of life: its .NET versions or dependencies are no longer supported. Receives nothing |

Minor and patch versions have the status of their major version. Notes for unsupported versions are archived, and are not included in the packages.


**Note**: minor and patch releases were not documented here until version 6 (v6.0.0).

---

---


## Minor releases

### v8.x.x

| Version                  | Date             | Summary |
|--------------------------|------------------|---------|
| [8.3.0](Minor/v8.3.0.md) | 31 December 2026 | Email retries in JC.Communication; SEO settings per host in JC.Web; secrets kept out of the audit trail; sign-ins re-checked every minute; fixes to transactions, clean-up jobs, rate limiting and the sitemap. Some fixes change behaviour, so read its upgrade steps |
| [8.2.0](Minor/v8.2.0.md) | 24 December 2026 | GitHub App authentication and a retry job for unsent reports in JC.Github; `UseProxyHeaders` and `UseHealthEndpoint` in JC.Web; role filter for the Hangfire dashboard; `Microsoft.Data.SqlClient` moves to 8.0.0 |
| [8.1.0](Minor/v8.1.0.md) | 22 December 2026 | `CoreHelpers.ConfigureCulture` sets an application's culture; `AddDockerSecrets` in JC.Web reads Docker secrets into configuration; sitemap, canonical and image URLs fixed on Linux; duplicate `type` removed from JSON-LD |

### v7.x.x

| Version                  | Date             | Summary                                                                                                                                                                                                                 |
|--------------------------|------------------|-------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| [7.1.0](../Archive/Release-Notes/Minor/v7.1.0.md) | 4 September 2026 | New JC.CAP package, single sign-on against CAP as the second identity authority; account-rule redirects carry a return URL; `RoleRecord` replaces the role tuple in `SystemRoles.GetAllRoles`; `LocalUrlHelper` in JC.Core |

### v6.x.x

| Version                  | Date           | Summary                                                                                                                                                                    |
|--------------------------|----------------|----------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| [6.1.0](../Archive/Release-Notes/Minor/v6.1.0.md) | 19 August 2026 | New JC.Content package — moderation, diffing, conversion, sanitisation and normalisation; read-only static files in JC.FileStorage; `ContentSanitiser` moves out of JC.Web |


---

---


## Patch releases
**Note**: Patch releases carry no separate release notes document; only the summary listed below.

**Global** means JC.Core and every package that depends on it. JC.SqlServer.Hangfire, CAP.SSO and JC.CLI are named when they are released too. A row without a version is a release of CAP.SSO or JC.CLI alone.

---

### Version 8
#### v8.2.x

| Version | Packages | Date             | Summary |
|---------|----------|------------------|---------|
| –       | JC.CLI | 31 December 2026 | 1.1.1 still finds the newest release notes when older ones have been archived, and links to upgrade steps in one place that does not move. |
| –       | JC.CLI | 30 December 2026 | 1.1.0 adds `dotnet jc update`, which moves an application's JC packages to newer versions together, then restores and syncs the guides. See [Update the packages](../../JC.CLI/README.md#update-the-packages). |
| 8.2.2   | Global, JC.SqlServer.Hangfire, JC.CLI | 30 December 2026 | Every package includes the suite's release notes, so updating any one of them brings the latest. [JC.CLI](../../JC.CLI/README.md) 1.0.1 copies the newest into the application beside the guides. No code changes. |
| 8.2.1   | Global, JC.SqlServer.Hangfire, JC.CLI | 30 December 2026 | Packages include their own setup, guide and API documents, which the new optional [JC.CLI](../../JC.CLI/README.md) tool (1.0.0) copies into an application for the versions it has restored. JC.Communication.Web's documents move to their own folder, and its guide now correctly names JC.Content as the home of `ContentSanitiser`. JC.Content takes AngleSharp 1.11.4. No API changes. |

#### v8.1.x

| Version | Packages | Date             | Summary |
|---------|----------|------------------|---------|
| 8.1.1   | JC.CAP, CAP.SSO | 22 December 2026 | Takes CAP.SSO 2.0.1. CAP.SSO, the contract package shared with CAP, now lives in this repository rather than CAP's own, and keeps its separate version. 2.0.1 has no code change; it moves to JC.Identity.Shared 8.1.0 and references a patched `Microsoft.Bcl.Cryptography` directly. |

#### v8.0.x

| Version | Packages | Date             | Summary |
|---------|----------|------------------|---------|
| 8.0.1   | Global, JC.SqlServer.Hangfire | 15 December 2026 | NuGet packages updated, including MailKit 5, HtmlSanitizer 11 and DiffPlex 1.9, with patched versions of `Newtonsoft.Json` and `Microsoft.Bcl.Cryptography` referenced directly. Fixes `ThreadActivityLoggingMode.ParticipantRemoved`, which shared its value with `All` and so logged every activity type; it is now `4` and `All` is `7`, so recompile, and update any configuration storing the number. Anything using `ContentSanitiserOptions.Configure` should be checked against HtmlSanitizer 11. Minor logging, exception and string comparison fixes. |

---

Patches to unsupported versions are in the [archived patch notes](../Archive/Release-Notes/Patch-Notes.md).
