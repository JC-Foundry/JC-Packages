# Archived patch releases

Patches to unsupported major versions. Current ones are in the [release notes](../../Release-Notes/README.md#patch-releases).

**Note**: Patch releases carry no separate release notes document; only the summary listed below.

**Global** means JC.Core and every package that depends on it. JC.SqlServer.Hangfire, CAP.SSO and JC.CLI are named when they are released too. A row without a version is a release of CAP.SSO or JC.CLI alone.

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
