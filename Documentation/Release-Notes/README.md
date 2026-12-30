# Release notes

Release notes for JC-Packages **major** versions. Each major release introduces breaking changes and includes a migration guide.
See minor and patch releases below.

| Version             | Date           | Summary                                                                                                                                                                                                     |
|---------------------|----------------|-------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| [v8.0.0](v8.0.0.md) | 4 December 2026 | Every package retargeted from net9.0 to net10.0 and net11.0; JC.MySql moves from Pomelo to Microting.EntityFrameworkCore.MySql, its successor, with no API change; JC.SqlServer.Hangfire references `Microsoft.Data.SqlClient` again |
| [v7.0.0](v7.0.0.md) | 25 August 2026 | JC.Identity.Shared updated with new IdentityMiddlewareOptions implementation. Adds the ability to create rule sets so that Identity Middleware fires on specific configured rule sets matching a condition. |
| [v6.0.0](v6.0.0.md) | 11 August 2026 | New JC.Tenancy, JC.Identity.Shared and JC.Identity.Shared.Web packages; tenant filtering becomes opt-in per DbContext; UI framework abstraction and SEO in JC.Web; email attachments                        |
| [v5.0.0](v5.0.0.md) | 17 July 2026   | `IMultiTenancy` and `Tenant` move from JC.Identity to JC.Core, so any package can be tenant-scoped; new JC.FileStorage and JC.FileStorage.Web packages                                                      |
| [v4.0.0](v4.0.0.md) | 4 July 2026    | Multi-DbContext support in the repository layer; context-aware background jobs                                                                                                                              |


**Note**: minor and patch releases were not documented here until version 6 (v6.0.0).

---

---


## Minor releases

### v8.x.x

| Version                  | Date             | Summary |
|--------------------------|------------------|---------|
| [8.2.0](Minor/v8.2.0.md) | 24 December 2026 | GitHub App authentication and a retry job for unsent reports in JC.Github; `UseProxyHeaders` and `UseHealthEndpoint` in JC.Web; role filter for the Hangfire dashboard; `Microsoft.Data.SqlClient` moves to 8.0.0 |
| [8.1.0](Minor/v8.1.0.md) | 22 December 2026 | `CoreHelpers.ConfigureCulture` sets an application's culture; `AddDockerSecrets` in JC.Web reads Docker secrets into configuration; sitemap, canonical and image URLs fixed on Linux; duplicate `type` removed from JSON-LD |

### v7.x.x

| Version                  | Date             | Summary                                                                                                                                                                                                                 |
|--------------------------|------------------|-------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| [7.1.0](Minor/v7.1.0.md) | 4 September 2026 | New JC.CAP package, single sign-on against CAP as the second identity authority; account-rule redirects carry a return URL; `RoleRecord` replaces the role tuple in `SystemRoles.GetAllRoles`; `LocalUrlHelper` in JC.Core |

### v6.x.x

| Version                  | Date           | Summary                                                                                                                                                                    |
|--------------------------|----------------|----------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| [6.1.0](Minor/v6.1.0.md) | 19 August 2026 | New JC.Content package — moderation, diffing, conversion, sanitisation and normalisation; read-only static files in JC.FileStorage; `ContentSanitiser` moves out of JC.Web |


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

### Version 7
#### v7.1.x

| Version | Packages | Date             | Summary                                                                                                                                                                                                                                                                    |
|---------|----------|------------------|----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| 7.1.5   | JC.CAP   | 8 September 2026 | Sign-out no longer sends `id_token_hint`. CAP ends the session on `client_id` and `post_logout_redirect_uri` alone, and the hint was a whole identity token carrying the user's roles, which OpenIddict then copied into the state token as well — around four kilobytes of query string, past IIS's 2048-character `maxQueryString`. The sign-out URL is now under a kilobyte. A handler also strips any hint an application sets itself out of the state token, so it can never be sent twice. |
| 7.1.4   | JC.CAP   | 4 September 2026 | `CapLinks.Profile` links to CAP's new profile page, the account's own details; `Manage` is now the account home, listing the applications the account can reach with the tabs to profile, security and personal data. Takes CAP.SSO 1.0.3. |
| 7.1.3   | JC.CAP   | 4 September 2026 | `CapLinks` can carry a return URL: `For(route, returnUrl)` and `RegisterReturningTo` append where CAP should send the user once it is done with them, so an account registered at CAP comes back to the application rather than being left on CAP's account pages. CAP accepts only an absolute URL on an origin the application registered. Takes CAP.SSO 1.0.2. |
| 7.1.2   | JC.CAP   | 4 September 2026 | A role refusal now answers as configured. `CapOptions.AccessDenied` selects a plain 403, the default, CAP's denied page, or a local page at `AccessDeniedPath`. Previously the cookie's framework default redirected to `/Account/AccessDenied`, which no consumer serves. |
| 7.1.1   | JC.CAP   | 4 September 2026 | Update to CAP.SSO from v1.0.0 to v1.0.1.                                                                                                                                                                                                                                   |


#### v7.0.x

| Version | Packages                                                      | Date           | Summary                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                    |
|---------|---------------------------------------------------------------|----------------|----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| 7.0.1   | JC.Identity.Shared<br/>JC.Identity.Shared.Web<br/>JC.Identity | 27 August 2026 | `IdentityRuleSet` gains `AdditionalExcludedPaths`, for paths that must stay reachable beyond the set's own access denied, logout and error routes; `ExcludedPaths` is still derived and now carries them too. The claims projection marks the system and unknown identities `IsEnabled`, so neither pseudo-identity reads as a disabled account to anything checking the flag outside the account rules. JC.Identity.Shared.Web and JC.Identity carry no code change and are bumped to keep the identity packages aligned. |

---

### Version 6
#### v6.1.x

| Version | Packages                              | Date           | Summary                                                                                                                                                                                             |
|---------|---------------------------------------|----------------|-----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| 6.1.1   | JC.FileStorage<br/>JC.FileStorage.Web | 21 August 2026 | Static files carry a last modified date, read from disk when the file is registered and on every read that reaches it; `AddFileStorageWeb` now forwards the static file parameters it was dropping. |

#### v6.0.x

| Version | Packages | Date           | Summary                                                                                                                                                                                           |
|---------|----------|----------------|---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| 6.0.1   | Global   | 11 August 2026 | Minor bug fixes relating to the new v6 release. Included attribute alignment on AuditEntry to its data mapping, meaning no migration was required; as well a smaller XML and documentation fixes. |

---