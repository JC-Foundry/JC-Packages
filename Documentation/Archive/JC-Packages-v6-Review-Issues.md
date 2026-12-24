# JC-Packages v6.0.0 — Post-Review Issues & Follow-up

> **Source:** Static deep-dive review of the completed v6.0.0 codebase and documentation.  
> **Review scope:** Entire repository tree, with deeper inspection of JC.Core, JC.Identity, JC.Identity.Shared, JC.Identity.Shared.Web, JC.Tenancy, JC.FileStorage, JC.Communication, JC.Web, JC.BackgroundJobs, JC.Github and provider packages.  
> **Important limitation:** No .NET SDK was available in the review environment, so these findings are based on static source/documentation inspection only. Build, migration and runtime validation are still required.

---

# 1. Priority Summary

## Fix first

1. **AuditEntry EF mapping does not match the model/release-notes limits.**
2. **`ApplyTenantFilters` may replace an application's existing global EF query filter.**
3. **`SoftDeleteCleanupJob` cannot honour retention for non-`AuditModel` soft-delete entities.**
4. **`ActivityLogMinimumRetentionRecords` is documented as per-thread, but implemented globally.**

## Clarify / harden

5. **FileStorage database transactions do not make filesystem operations atomic.**
6. Repository soft-delete reflection could validate writable/property shape more defensively.
7. Toast container IDs should ideally be JavaScript-string encoded before injection into inline JS.
8. Sitemap timestamp handling could be clearer/safer around `DateTime` kind/time zones.

## Documentation / packaging polish

9. Release notes say **three** schema changes but list **four** universal schema changes.
10. XML documentation wording overstates coverage as “every public member”.
11. `JC.Identity.Shared` package metadata still contains the `system-roles` tag.
12. One stray `'` exists after the `DefaultClaims.RegistrationUtc` XML summary.
13. Some root documentation loosely says Shared contains `IUserInfo`, when Core owns the contract and Shared owns the implementation/projection.

## Process / regression protection

14. No test projects were found in the repository. v6 has reached the point where a small architectural regression suite would provide significant value.

---

# 2. AuditEntry Mapping Mismatch

**Priority:** High  
**Type:** Definite code vs model/documentation mismatch  
**Area:** `JC.Core` auditing / EF schema

The v6 model and release documentation establish the following limits:

```text
Id                   36
UserId               50
UserName            256
ActionUserId         50
SourceApplication   512
TableName           512
EntityKey          1024
```

However, `AuditEntryMapping` still configures several properties with different lengths:

```text
Id                   36    ✓
UserId              256    ✗ expected 50
UserName            256    ✓
ActionUserId        256    ✗ expected 50
SourceApplication   256    ✗ expected 512
TableName           256    ✗ expected 512
EntityKey           512    ✗ expected 1024
```

## Why this matters

Fluent EF configuration participates in the final EF model and may override or conflict with the attributes/documented contract.

The most important mismatches are the *smaller* configured limits:

```text
SourceApplication   intended 512 → mapped 256
TableName           intended 512 → mapped 256
EntityKey          intended 1024 → mapped 512
```

That means values considered valid by the model/service contract may exceed the actual generated database column.

## Suggested fix

Update `AuditEntryMapping` to exactly match the public model/documented limits.

Then verify the generated v6 migration contains the intended lengths and no unexpected schema churn.

## Validation

- Generate a clean migration from the corrected model.
- Compare all `AuditEntries` columns against the v6 release notes.
- Insert/write values near the documented maximum lengths.
- Confirm `AuditService` truncation and database column sizes agree.

---

# 3. Tenant Filters May Replace Existing Global Query Filters

**Priority:** High  
**Type:** Framework integration risk  
**Area:** `JC.Tenancy` / EF Core query filtering

`ApplyTenantFilters` installs a global query filter using the normal `HasQueryFilter(...)` API.

Conceptually:

```csharp
modelBuilder.Entity(entityType.ClrType)
    .HasQueryFilter(BuildTenantFilter(...));
```

On the EF Core generation targeted by v6, an entity effectively has one unnamed global query-filter expression. Calling `HasQueryFilter` again may replace an existing filter rather than automatically combining it.

## Example

A consuming application may already configure:

```text
Document global filter:
    IsVisible == true
```

Then JC.Tenancy applies:

```text
Document global filter:
    TenantId == CurrentTenantId
```

The resulting model may preserve tenant isolation while unintentionally dropping the application's previous global filter.

Depending on what that filter represented, the effect could range from harmless to security-sensitive.

## Suggested options

### Option A — Compose filters

Read any existing filter expression and combine:

```text
existingFilter
AND
tenantFilter
```

This is the most transparent behaviour if reliable expression composition can be implemented.

### Option B — Fail loudly

If an entity already has a global filter, throw a clear configuration exception requiring the consumer to compose it deliberately.

This is less convenient but safer than silently replacing application policy.

## Validation

Create an integration test entity with:

- `IMultiTenancy`;
- an existing non-tenancy query filter.

Then verify both predicates remain active after `ApplyTenantFilters`.

---

# 4. SoftDeleteCleanupJob Retention for Non-AuditModel Entities

**Priority:** Medium-High  
**Type:** Definite behaviour vs documentation mismatch  
**Area:** `JC.Core` cleanup jobs

The soft-delete cleanup discovery supports:

1. entities deriving from `AuditModel`; and
2. arbitrary entities exposing a boolean `IsDeleted` property.

For an `AuditModel`, retention can be correctly evaluated using deletion timestamp metadata.

Conceptually:

```text
IsDeleted == true
AND
DeletedUtc < retention cutoff
```

For a plain entity containing only:

```csharp
public bool IsDeleted { get; set; }
```

there is no deletion timestamp available.

The cleanup therefore effectively becomes:

```text
IsDeleted == true
```

and every soft-deleted row is eligible for permanent removal on the next cleanup execution, regardless of the configured retention period.

## Why this matters

The documentation currently describes retention as applying to discovered soft-deletable entities generally.

The implementation cannot provide time-based retention unless a deletion timestamp exists.

## Suggested fixes

Choose one explicit contract.

### Option A — Restrict retention cleanup

Only automatically purge entities implementing/deriving from a contract that provides deletion timestamp metadata.

### Option B — Define immediate purge semantics

Explicitly document that plain `IsDeleted` entities have no retention information and are therefore immediate cleanup candidates.

Option A is safer and more intuitive.

## Validation

Test:

- `AuditModel` entity deleted inside retention period;
- `AuditModel` entity older than cutoff;
- plain `IsDeleted` entity.

Ensure behaviour matches the final documented contract.

---

# 5. Activity Log Minimum Retention Is Not Per Thread

**Priority:** Medium  
**Type:** Definite behaviour vs documentation mismatch  
**Area:** `JC.Communication` messaging cleanup

`ActivityLogMinimumRetentionRecords` is documented as a minimum number of activity records retained **per thread**.

The cleanup implementation instead applies the retained-record skip across the complete eligible activity-log result set.

Conceptually:

```text
all old activity logs
→ newest first
→ keep N
→ delete remainder
```

There is no grouping by `ThreadId`.

## Consequence

One busy conversation can consume all of the retained records while another thread loses all of its historical activity records.

## Suggested fix

If the documented behaviour is intended, group retention by thread:

```text
GroupBy(ThreadId)
→ retain newest N in each group
→ delete remaining eligible rows
```

If global retention is actually intended, rename the setting and update documentation.

## Validation

Create at least two threads with old activity records and verify each independently retains the configured minimum.

---

# 6. FileStorage Transactions Are Not Fully Atomic Across DB + Filesystem

**Priority:** Medium  
**Type:** Documentation / failure-boundary clarification  
**Area:** `JC.FileStorage`

FileStorage coordinates database mutations and physical filesystem operations inside a database transaction.

A save broadly follows:

```text
begin DB transaction
→ add/update SavedFile
→ write physical file
→ commit DB transaction
```

A delete broadly follows:

```text
begin DB transaction
→ soft-delete SavedFile
→ delete physical file
→ commit DB transaction
```

This improves coordination, but a database transaction cannot roll back filesystem operations.

## Save failure case

If the physical file is written successfully and the DB commit then fails:

```text
filesystem: file exists
database: record rolled back
```

The file may become orphaned.

## Delete failure case

If the physical file is deleted successfully and the DB commit then fails:

```text
filesystem: file gone
database: record may roll back to active
```

The record may point to a missing file.

## Suggested action

The current implementation is reasonable as **best-effort coordinated persistence**.

Documentation/comments should avoid implying full atomicity across both systems.

Possible later hardening:

- compensating file deletion after failed save commit;
- compensating/restoration strategy for deletes;
- temporary-file + commit/move pattern;
- repair/reconciliation job.

None of these are necessarily required for v6.0.x if the limitation is documented accurately.

---

# 7. Repository Soft-Delete Reflection Hardening

**Priority:** Low  
**Type:** Defensive hardening  
**Area:** `JC.Core` repositories

Repository soft-delete behaviour relies on reflection/convention around an `IsDeleted` property.

The current path could be more defensive about validating that the discovered property:

- is Boolean;
- is writable;
- has the expected shape.

A malformed consumer entity could otherwise fail later during reflection-based mutation.

## Suggested fix

Centralise validation of the soft-delete property contract before attempting `SetValue`.

This is not a normal-path v6 bug; it is defensive framework hardening.

---

# 8. Toast Inline JavaScript Encoding

**Priority:** Low  
**Type:** Security/robustness hardening  
**Area:** `JC.Web`

Configured toast/container identifiers are used inside generated inline JavaScript.

HTML encoding and JavaScript-string encoding are different contexts.

The current value is developer configuration rather than arbitrary visitor content, so practical risk is low, but formal output safety would be stronger if the value were encoded specifically for a JavaScript string or serialised through JSON.

## Suggested fix

Use a JavaScript/JSON-safe encoder when inserting configured identifiers into generated JavaScript.

---

# 9. Sitemap DateTime Semantics

**Priority:** Low  
**Type:** API clarity / correctness hardening  
**Area:** `JC.Web` SEO

Sitemap timestamp output can potentially label/format a `DateTime` as UTC without sufficiently explicit semantics when the caller supplies a local or `Unspecified` value.

## Suggested options

- prefer `DateTimeOffset`;
- explicitly convert according to documented rules;
- reject/normalise `DateTimeKind.Unspecified`;
- document that callers must supply UTC.

This is a correctness/polish item, not a major v6 issue.

---

# 10. Release Notes Schema Count

**Priority:** Low  
**Type:** Documentation defect

The v6 release notes state:

> Three schema changes

but the migration table contains four universal changes:

1. `AuditEntries` column lengths;
2. `SavedFiles` tenant foreign-key removal;
3. `EmailAttachmentLogs` table;
4. unique index on `Tenants.Name`.

The conditional `Tenant` → `Tenants` table rename is separately described and does not need to be counted as universal.

## Suggested fix

Change:

```text
Three schema changes
```

to:

```text
Four schema changes
```

in all relevant release-note locations.

---

# 11. XML Documentation Coverage Wording

**Priority:** Low  
**Type:** Documentation polish

Release documentation currently says XML documentation provides IntelliSense on **every public member**.

The build configuration suppresses CS1591 and explicitly does not require every public member to have `///` documentation.

The accurate claim is that every package now **ships XML documentation files**, providing IntelliSense for documented APIs and enabling cref validation.

## Suggested wording

> Every package now ships XML documentation, providing IntelliSense for documented public APIs and enabling compile-time cref validation.

---

# 12. JC.Identity.Shared Package Tag

**Priority:** Low  
**Type:** Package metadata polish

`JC.Identity.Shared.csproj` still includes a package tag equivalent to:

```text
system-roles
```

after `SystemRoles` was correctly moved back to `JC.Identity`.

Shared now deliberately defines no application role taxonomy.

## Suggested fix

Remove the stale `system-roles` package tag.

---

# 13. Stray XML Documentation Character

**Priority:** Trivial  
**Type:** Documentation typo

A stray:

```text
'
```

appears after the `DefaultClaims.RegistrationUtc` XML `</summary>`.

Remove during final polish.

---

# 14. Shared / IUserInfo Wording

**Priority:** Low  
**Type:** Architectural documentation precision

Some root-level wording loosely implies `JC.Identity.Shared` contains `IUserInfo`.

The final boundary is more precise:

```text
JC.Core
    owns IUserInfo contract

JC.Identity.Shared
    owns UserInfoBase / default implementation
    owns projection machinery
```

## Suggested fix

Where practical, replace wording such as:

> Shared contains IUserInfo

with:

> Shared provides the default IUserInfo implementation and identity-projection runtime.

This keeps documentation aligned with the final dependency graph.

---

# 15. Missing Automated Regression Tests

**Priority:** Medium / strategic  
**Type:** Process / framework maturity

No test projects were found in the reviewed repository tree.

v6 now contains enough reflection, EF model generation, query-filter behaviour, caching, middleware ordering, background cleanup logic and cross-package contracts that a small targeted regression suite would provide substantial value.

This does **not** require attempting exhaustive unit coverage.

The highest-value tests would capture architectural invariants that should never regress.

## Suggested first tests

### Identity

- `BaseUser` remains usable by `UserManager` / `SignInManager`.
- `BaseUser` does not receive tenant global filtering.
- local identity projects `IdentityAuthority.Local`.
- `IdentityTenantId` correctly maps to the existing `TenantId`.

### Tenancy

- null tenant sees only null-tenant rows;
- tenant A cannot see tenant B rows;
- multiple DbContexts share the same operational tenant;
- `AllTenants` denies by default;
- configured bypass role succeeds;
- `AllTenantsUnsafe` bypasses filtering;
- existing global query filters are preserved/composed;
- cache invalidates after `ITenantStore` writes.

### Core cleanup

- soft-delete retention honours `DeletedUtc`;
- unsupported non-timestamp soft deletion behaves according to the final documented rule.

### Communication

- activity minimum retention is enforced per thread if that remains the intended contract.

### FileStorage

- save/delete failure-path behaviour is explicitly exercised and documented.

---

# 16. Recommended Follow-up Order

## Immediate / before treating v6.0.0 as fully polished

- [ ] Correct `AuditEntryMapping`.
- [ ] Resolve tenant-filter composition with existing EF global filters.
- [ ] Fix or redefine non-`AuditModel` soft-delete cleanup retention.
- [ ] Fix or redefine activity-log minimum retention semantics.
- [ ] Correct release-note schema count.
- [ ] Remove stale `system-roles` Shared package tag.
- [ ] Remove XML documentation typo.

## Shortly after / 6.0.x hardening

- [ ] Clarify FileStorage transaction guarantees.
- [ ] Harden soft-delete reflection validation.
- [ ] JavaScript-string encode toast configuration output.
- [ ] Clarify sitemap timestamp semantics.
- [ ] Tighten Shared / `IUserInfo` documentation wording.
- [ ] Add a small architectural regression test suite.

---

# 17. Overall Assessment

None of the findings above undermine the main v6 architecture.

The final package boundaries are materially stronger than v5:

```text
JC.Core
    shared suite contracts and infrastructure

JC.Identity.Shared
    authority-neutral identity runtime

JC.Identity.Shared.Web
    ASP.NET Core adapter for the shared runtime

JC.Identity
    local ASP.NET Identity implementation

JC.Tenancy
    independent application tenancy engine
```

The issues found are predominantly:

- specific implementation mismatches;
- one important EF integration edge;
- cleanup-retention inconsistencies;
- documentation/polish items;
- missing regression protection.

They are suitable for targeted v6.0.x follow-up rather than another architectural redesign.
