# JC.Core — Setup

## Prerequisites

- [.NET 10.0 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) or later
- An existing ASP.NET Core project with an Entity Framework Core `DbContext`
- See [Installation](../../README.md#installation) for how to add JC-Packages to your project

## 0. Add the package

Add a project reference to `JC.Core`:

```xml
<ProjectReference Include="path/to/JC.Core/JC.Core.csproj" />
```

See [Versioning Strategy](../../README.md#versioning-strategy) to understand which version to use.

## 1. Quick setup

### DbContext

Your `DbContext` must extend `DataDbContext` to get automatic audit trail logging on `SaveChangesAsync`. `DataDbContext` already implements `IDataDbContext` for you:

```csharp
public class AppDbContext : DataDbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Product> Products { get; set; }
    public DbSet<Order> Orders { get; set; }
}
```

### Services — `Program.cs`

```csharp
// Register JC.Core services — repository pattern, audit trail, and repository manager
builder.Services.AddCore<AppDbContext>();
```

### Defaults

When called, `AddCore<TContext>` registers:

| Registration | Lifetime | Description |
|-------------|----------|-------------|
| `IDataDbContext` → `TContext` | Scoped | Your DbContext as the data context |
| `DbContext` → `TContext` | Scoped | Your DbContext as the base EF Core context |
| `IRepositoryManager` → `RepositoryManager` | Scoped | Unit of work with repository access and transaction support |

Repositories are obtained from `IRepositoryManager` — inject it and call `GetRepository<T>()` for any entity type. There is no per-entity registration step: repository contexts are created on demand the first time they're requested and cached for the lifetime of the scope.

All registrations use `TryAddScoped` — if you've already registered a service (e.g. `DbContext`), it won't be overwritten.

### Automatic behaviour

With no additional configuration, `SaveChangesAsync` on your `DataDbContext` will:

1. Inspect the EF Core `ChangeTracker` for modified entities
2. Log audit entries for updates, deletes, soft-deletes, and restores immediately
3. Save changes to the database
4. Log audit entries for creates (deferred until after save so database-generated IDs are captured)
5. Save the create audit entries

Audit entries are written to an `AuditEntries` table with the context-level user (`UserId`/`UserName`), the entity-stamped actor (`ActionUserId`), the writing application (`SourceApplication`), the table name, action type, timestamp, and a JSON snapshot of the entity data. `DataDbContext` resolves the ambient `IUserInfo` from the application service provider — when an identity package is registered, `UserId`/`UserName` record that user; when none is and `IUserInfo` cannot be resolved, they fall back to `IUserInfo.MissingUserInfoId` (`"<NONE>"`). See the [Guide](Guide.md#context-user-vs-action-user) for how `ActionUserId` and `IsActionIdPreferred` capture the actor stamped by the repository layer, and [Distinguishing applications](Guide.md#distinguishing-applications) for `SourceApplication`.

**Immutability enforcement:** The audit service enforces strict rules for certain entity types:

| Entity type | Create | Hard delete | Update / Soft-delete / Restore |
|-------------|--------|-------------|-------------------------------|
| `LogModel` inheritors | Skipped (the log *is* its own audit trail) | Audit entry logged | Throws `InvalidOperationException` |
| `AuditEntry` | Skipped | Skipped (housekeeping) | Throws `InvalidOperationException` |

This prevents audit-of-audit duplication and enforces that log and audit entries are immutable once written.

### Entity model hierarchy

JC.Core provides a three-level model hierarchy for entities that need automatic audit field population:

```
BaseCreateModel          — creation fields only (CreatedById, CreatedUtc)
├── LogModel             — immutable log entities (create + hard delete only)
└── AuditModel           — full lifecycle (create, update, soft-delete, restore)
```

- **`BaseCreateModel`** — the shared base class. Provides `CreatedById`, `CreatedUtc`, and `FillCreated()`. Used by the repository to populate creation fields on any entity in the hierarchy. **Never extend this directly** — always use `LogModel` or `AuditModel`. Inheriting from `BaseCreateModel` directly bypasses the audit service's type discrimination and immutability enforcement.
- **`LogModel`** — extends `BaseCreateModel`. A marker class with no extra properties. Entities extending `LogModel` are treated as immutable once created — the audit service will throw if an update, soft-delete, or restore is attempted. Only creation and hard deletion are permitted.
- **`AuditModel`** — extends `BaseCreateModel`. Adds modification, soft-delete, and restore fields with corresponding `Fill*` methods.

Entities extending `AuditModel` automatically have their audit fields populated by the repository:

| Field | Populated when | Value |
|-------|---------------|-------|
| `CreatedById` / `CreatedUtc` | Entity is added | Current user ID and UTC timestamp |
| `LastModifiedById` / `LastModifiedUtc` | Entity is updated | Current user ID and UTC timestamp |
| `DeletedById` / `DeletedUtc` / `IsDeleted` | Entity is soft-deleted | Current user ID, UTC timestamp, `true` |
| `RestoredById` / `RestoredUtc` | Entity is restored | Current user ID, UTC timestamp; clears deleted fields |

Entities extending `LogModel` have only the creation fields populated:

| Field | Populated when | Value |
|-------|---------------|-------|
| `CreatedById` / `CreatedUtc` | Entity is added | Current user ID and UTC timestamp |

## 2. Full configuration

### AddCore — service registration

```csharp
// Default — no application name stamped onto audit entries
builder.Services.AddCore<AppDbContext>();

// Optional — stamp this application's name onto every audit entry it writes
builder.Services.AddCore<AppDbContext>(applicationName: "AdminPortal");
```

`AddCore` has a single generic type parameter:

| Type parameter | Constraint | Description |
|---------------|-----------|-------------|
| `TContext` | `DbContext, IDataDbContext` | Your application's DbContext. Extend `DataDbContext` which implements `IDataDbContext` for you |

And a single optional parameter:

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `applicationName` | `string?` | `null` | Stamped onto `AuditEntry.SourceApplication` for every entry this application writes. Leave `null` unless you need to attribute audit records to a specific application — see below. |

Aside from `applicationName`, `AddCore` registers all services with sensible defaults. Customisation happens through DbContext configuration.

#### Source application and shared databases

`applicationName` sets `CoreAuditOptions.ApplicationName`, which the audit service stamps onto `AuditEntry.SourceApplication`. This matters when **several applications write to the same database**: each application's entries carry its own name, so a reader can tell which application produced a record — and therefore whether its `UserId`/`ActionUserId` values resolve against that application's user store rather than coincidentally matching an unrelated user with the same id. When left `null`, `SourceApplication` is written as `null`.

`CoreAuditOptions` is a plain options class resolved through `IOptions<CoreAuditOptions>`; passing `applicationName` to `AddCore` is all it needs, unless you [redact values](#keeping-secrets-out-of-the-audit-trail). See the [Guide](Guide.md#distinguishing-applications) for the shared-database scenario in full.

#### Keeping secrets out of the audit trail

The audit trail records property values, so mark any that are secret. The change is still recorded, with the value shown as `[redacted]`.

On your own entities, use the attribute:

```csharp
public class ApiClient : AuditModel
{
    public string Name { get; set; }

    [AuditRedact]
    public string SecretKey { get; set; }
}
```

For a class you cannot edit, use the options:

```csharp
builder.Services.Configure<CoreAuditOptions>(options =>
    options.Redact<ThirdPartyClient>(nameof(ThirdPartyClient.ClientSecret)));
```

`Redact` also covers derived classes, and throws if the class has no property with that name. JC.Identity redacts its own secrets, so they need nothing here.

### ConfigureCulture — application culture

Sets the default culture for the application's threads, and the culture the suite formats display dates under. Call it once at the top of `Program.cs`:

```csharp
CoreHelpers.ConfigureCulture("en-GB");
```

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `culture` | `string` | `"en-GB"` | A culture name, such as `"fr-FR"` |

**Without this call**, the application's threads keep the host's culture, while dates the suite formats for display still use `en-GB`.

**Globalisation-invariant mode is not supported.** Alpine-based .NET images enable it by default, and named cultures do not exist there, so `CoreHelpers.Culture` cannot be created. Install ICU in the image and set `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT` to `false`.

See the [Guide](Guide.md#culture) for formatting with the configured culture.

### Accessing repositories

There is no registration step for individual entity types. Repositories are obtained at runtime from `IRepositoryManager` — inject it and call `GetRepository<T>()` for any entity type, or `For<TContext>()` to target a [managed context](#multiple-dbcontexts--managed-contexts). Contexts are created on demand and cached for the lifetime of the scope. See the [Guide](Guide.md) for usage.

### DataDbContext — extending the base context

`DataDbContext` provides the two-phase audit trail on `SaveChangesAsync`. Your DbContext should extend it:

```csharp
public class AppDbContext : DataDbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Product> Products { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder); // Configures AuditEntry indexes — always call base
        // ...your entity configuration...
    }
}
```

`base.OnModelCreating` configures the `AuditEntry` entity with:

| Configuration | Detail |
|--------------|--------|
| Primary key | `Id` — string, max 36 characters (GUID) |
| Index | `UserId` (max 256 characters) |
| Index | `ActionUserId` (max 256 characters) |
| Index | `SourceApplication` (max 256 characters) |
| Index | `TableName` (max 256 characters) |
| Index | `AuditDate` |
| Index | `TableName, EntityKey` (composite — for looking up a single entity's history) |
| Max length | `UserName` (max 256 characters) |
| Max length | `EntityKey` (max 512 characters — accommodates long or composite consumer keys) |
| Required properties | `Action`, `AuditDate` |

This configuration lives in `AuditEntryMapping.MapAuditEntry`, which is shared with JC.Identity's `IdentityDataDbContext` so the audit table is mapped identically in every context.

### AuditModel — auditable entities

Extend `AuditModel` for entities that need full lifecycle audit fields:

```csharp
public class Product : AuditModel
{
    public int Id { get; set; }
    public string Name { get; set; }
    public decimal Price { get; set; }
}
```

All audit properties have private setters — they can only be populated through the `Fill*` methods, which are called automatically by `RepositoryContext<T>`:

| Method | Defined on | Called by | Sets |
|--------|-----------|----------|------|
| `FillCreated(userId)` | `BaseCreateModel` | `AddAsync` / `AddRangeAsync` | `CreatedById`, `CreatedUtc` |
| `FillModified(userId)` | `AuditModel` | `UpdateAsync` / `UpdateRangeAsync` | `LastModifiedById`, `LastModifiedUtc` |
| `FillDeleted(userId)` | `AuditModel` | `SoftDeleteAsync` / `SoftDeleteRangeAsync` | `DeletedById`, `DeletedUtc`, `IsDeleted = true`; clears restored fields |
| `FillRestored(userId)` | `AuditModel` | `RestoreAsync` / `RestoreRangeAsync` | `RestoredById`, `RestoredUtc`, `IsDeleted = false`; clears deleted fields |

`FillCreated` is on `BaseCreateModel`, so it applies to both `AuditModel` and `LogModel` entities. It only sets values if they haven't already been populated (idempotent).

### LogModel — immutable log entities

Extend `LogModel` for entities that represent immutable log records (e.g. email logs, notification logs):

```csharp
public class EmailLog : LogModel
{
    public string Id { get; set; }
    public string Recipient { get; set; }
    public DateTime SentUtc { get; set; }
}
```

`LogModel` entities get `CreatedById` and `CreatedUtc` populated on add, just like `AuditModel`. The key difference is enforcement — the audit service throws `InvalidOperationException` if any code attempts to update, soft-delete, or restore a `LogModel` entity. Only creation and hard deletion are permitted.

### Non-model entities

Entities that don't extend `AuditModel` or `LogModel` can still use the repository pattern — they just won't get automatic audit field population. Soft-delete still works if the entity has a public `bool IsDeleted` property (detected via reflection).

### IRepositoryContext — repository operations

Every repository method that modifies data accepts two optional parameters:

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `userId` | `string?` | `null` | Override the user ID for audit fields. When `null`, uses the current `IUserInfo.UserId` from DI |
| `saveNow` | `bool` | `true` | When `true`, calls `SaveChangesAsync` immediately. Set to `false` to batch multiple operations before saving |

Example with explicit options:

```csharp
// Batch two adds without saving, then save once
await productRepo.AddAsync(product1, saveNow: false);
await productRepo.AddAsync(product2, saveNow: false);
await repositoryManager.SaveChangesAsync();

// Override the user ID for audit purposes
await productRepo.UpdateAsync(product, userId: "system-migration");
```

### IRepositoryManager — unit of work and transactions

`IRepositoryManager` provides repository access and transaction management:

```csharp
// Get a repository at runtime
var repo = repositoryManager.GetRepository<Product>();

// Transaction support
await using var transaction = await repositoryManager.BeginTransactionAsync();
try
{
    await productRepo.AddAsync(product, saveNow: false);
    await orderRepo.AddAsync(order, saveNow: false);
    await repositoryManager.CommitTransactionAsync(); // Saves and commits
}
catch
{
    await repositoryManager.RollbackTransactionAsync();
    throw;
}
```

`CommitTransactionAsync` calls `SaveChangesAsync` before committing. `RollbackTransactionAsync` and `CommitTransactionAsync` both throw `InvalidOperationException` if no transaction has been started.

### Multiple DbContexts — managed contexts

`IRepositoryManager` can work with more than one `DbContext` in the same application — useful when a single process reads and writes several databases (for example a central admin application that manages several other applications' data).

Register your default context with `AddCore`, then register each additional context in DI as you would any EF Core context (for example with a JC database provider). Each managed context should extend `DataDbContext` so it gets the same audit trail behaviour as your default context:

```csharp
// Default context — registered with AddCore
builder.Services.AddCore<AppDbContext>();
builder.Services.AddMySqlDatabase<AppDbContext>(builder.Configuration, migrationsAssembly: "MyApp");

// Additional managed context — its own connection string, registered as a normal DbContext
builder.Services.AddMySqlDatabase<PortfolioDbContext>(builder.Configuration,
    migrationsAssembly: "Portfolio.Data",
    connectionStringName: "PortfolioConnection");
```

Each context resolves its own connection string from configuration:

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "your-default-connection-string",
    "PortfolioConnection": "your-portfolio-connection-string"
  }
}
```

No further registration is required — `IRepositoryManager.For<TContext>()` resolves each managed context from DI at runtime. See the [Guide](Guide.md) for reading and writing managed contexts, addressing shared entity types, and per-context transactions.

### IBackgroundJob — cross-package background jobs

JC.Core defines the `IBackgroundJob` interface so that any package can declare background jobs without depending on JC.BackgroundJobs:

```csharp
public interface IBackgroundJob
{
    Task ExecuteAsync(CancellationToken cancellationToken = default);
}
```

JC.Core only *defines* jobs — it does not execute them. The consuming application must use [JC.BackgroundJobs](../JC.BackgroundJobs/Setup.md) (hosted services or Hangfire) to register and schedule job execution. JC.Core itself provides two built-in cleanup jobs: `AuditCleanupJob` and `SoftDeleteCleanupJob`. Each has a non-generic form that targets your default context, and a generic `<TContext>` form (e.g. `AuditCleanupJob<AppDbContext>`) for targeting a specific managed context.

### ConfigureCoreBackgroundJobs — background job options

Configures `CoreBackgroundJobOptions` for the built-in cleanup jobs. Only call this if you need to override the defaults — `IOptions<CoreBackgroundJobOptions>` resolves with defaults automatically even without explicit registration.

```csharp
builder.Services.ConfigureCoreBackgroundJobs(options =>
{
    // Audit cleanup
    options.EnableAuditCleanupJob = true;
    options.AuditRetentionMonths = 6;
    options.MinimumRetentionRecords = 30;
    options.RetentionRecordsPerTable = true;
    options.AuditCleanupChunkingValue = 500;

    // Soft-delete cleanup
    options.EnableSoftDeleteCleanupJob = false;
    options.SoftDeleteRetentionMonths = 24;
    options.SetSoftDeleteRetentionBlacklist("product", "order"); // Entity names to exclude (case-insensitive)
});
```

#### `CoreBackgroundJobOptions`

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `EnableAuditCleanupJob` | `bool` | `true` | Enables the audit cleanup job |
| `AuditRetentionMonths` | `ushort` | `6` | Audit entries older than this are eligible for cleanup |
| `MinimumRetentionRecords` | `ushort` | `30` | Number of expired audit entries to keep, newest first |
| `RetentionRecordsPerTable` | `bool` | `true` | When `true`, minimum retention is applied per table; when `false`, globally |
| `AuditCleanupChunkingValue` | `ushort` | `500` | Maximum records to delete per execution, oldest first. `0` removes the limit |
| `EnableSoftDeleteCleanupJob` | `bool` | `false` | Enables the soft-delete cleanup job (off by default) |
| `SoftDeleteRetentionMonths` | `ushort` | `24` | Soft-deleted entities older than this are hard-deleted |
| `SoftDeleteRetentionBlacklist` | `List<string>` | `[]` | Entity type names excluded from soft-delete cleanup (case-insensitive). Set via `SetSoftDeleteRetentionBlacklist()` |

#### AuditCleanupJob

`AuditCleanupJob<TContext>` deletes audit entries in `TContext`'s database older than `AuditRetentionMonths`, respecting `MinimumRetentionRecords` (globally or per table depending on `RetentionRecordsPerTable`). Each run deletes up to `AuditCleanupChunkingValue` entries, oldest first, so a large backlog takes several runs to clear. A non-generic `AuditCleanupJob` is also provided that targets your default context.

#### SoftDeleteCleanupJob

`SoftDeleteCleanupJob<TContext>` discovers all entity types in `TContext`'s model that extend `AuditModel` or have a `bool IsDeleted` property. Hard-deletes soft-deleted entities older than `SoftDeleteRetentionMonths`. For `AuditModel` entities, filters by `DeletedUtc` in the database query. For non-`AuditModel` entities with `IsDeleted`, builds an expression tree so EF Core translates the filter to SQL. Respects `SoftDeleteRetentionBlacklist` to skip specific entity types. A non-generic `SoftDeleteCleanupJob` is also provided that targets your default context.

**Important:** These jobs are not self-executing. Configuring the options here only controls their behaviour — you still need to register them as background jobs using JC.BackgroundJobs for them to actually run. Without that registration, the jobs will never be invoked. See the JC.BackgroundJobs documentation for how to register and schedule jobs:

- [JC.BackgroundJobs — Setup](../JC.BackgroundJobs/Setup.md)
- [JC.BackgroundJobs — Guide](../JC.BackgroundJobs/Guide.md)
- [JC.BackgroundJobs — API Reference](../JC.BackgroundJobs/API.md)

### MigrateDatabaseAsync — automatic migration

Apply pending EF Core migrations at startup:

```csharp
var app = builder.Build();
await app.Services.MigrateDatabaseAsync<AppDbContext>();
```

This creates an async scope, resolves the `DbContext`, and calls `Database.MigrateAsync()`. Useful for development — in production, prefer `dotnet ef database update` or a migration pipeline.

## 3. Apply migrations

JC.Core introduces the `AuditEntries` table through `DataDbContext`. After setting up your `DbContext`, generate and apply the initial migration:

```bash
dotnet ef migrations add InitialCore --project YourApp
dotnet ef database update --project YourApp
```

Alternatively, generate the migration and apply it programmatically at startup instead of running `dotnet ef database update`:

```bash
dotnet ef migrations add InitialCore --project YourApp
```

```csharp
await app.Services.MigrateDatabaseAsync<AppDbContext>();
```

The `AuditEntries` table includes the `ActionUserId`, `SourceApplication`, and `IsActionIdPreferred` columns. If you are adding these to an existing integration, generate a new migration so they are applied to your database:

```bash
dotnet ef migrations add AuditActorColumns --project YourApp
dotnet ef database update --project YourApp
```

## 4. Verify

1. Run the application.
2. Create or update an entity through a repository context.
3. Query the `AuditEntries` table — you should see an entry with the action type, table name, user ID, timestamp, and a JSON snapshot of the entity.

## Next steps

- [Guide](Guide.md) — repository pattern usage, soft-delete querying, pagination, and utility helpers.
- [API Reference](API.md)
