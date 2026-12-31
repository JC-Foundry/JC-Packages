# JC.Core — Guide

Covers repository pattern usage, multiple DbContexts, soft-delete and restore, pagination, audit trail behaviour, entity model hierarchy, background jobs, transactions, and utility helpers. See [Setup](Setup.md) for registration.

## Repository pattern

### Basic CRUD

Inject `IRepositoryManager` and obtain a typed repository with `GetRepository<T>()`:

```csharp
public class ProductService(IRepositoryManager repositories)
{
    private readonly IRepositoryContext<Product> _products = repositories.GetRepository<Product>();

    public async Task<Product> CreateAsync(string name, decimal price)
    {
        var product = new Product { Name = name, Price = price };
        return await _products.AddAsync(product);
    }

    public async Task<Product?> GetAsync(int id)
    {
        return await _products.GetByIdAsync(id);
    }

    public async Task<List<Product>> GetAllActiveAsync()
    {
        return await _products.GetAllAsync(p => !p.IsDeleted);
    }

    public async Task UpdateAsync(Product product)
    {
        await _products.UpdateAsync(product);
    }
}
```

Every `AddAsync` call automatically populates `CreatedById` and `CreatedUtc` on entities extending `BaseCreateModel` (which includes both `AuditModel` and `LogModel`). Every `UpdateAsync` populates `LastModifiedById` and `LastModifiedUtc` on `AuditModel` entities. The user ID comes from `IUserInfo.UserId`. Where an identity package is registered this is the authenticated user, or whoever was established for a background job; where none is registered and `IUserInfo` cannot be resolved at all, it falls back to `IUserInfo.MissingUserInfoId` (`"<NONE>"`).

Those two are not the same state. An identity package that is registered but has not yet projected anything leaves the instance holding its system-user defaults, so the write is attributed to `"System__ID"` rather than `"<NONE>"`.

**Nuance:** These entity audit fields (`CreatedById` and friends) are populated by the repository, which resolves `IUserInfo` from DI. The audit *trail* (`AuditEntry` rows) is written separately by the context on `SaveChangesAsync`, and `DataDbContext` now resolves the same ambient `IUserInfo` from the application service provider — so its entries record the real user when one is available and fall back to `"<NONE>"` only when no `IUserInfo` is registered. The entry additionally captures the repository-stamped actor in `ActionUserId`; see [Context user vs action user](#context-user-vs-action-user).

### Querying

`GetAll` returns an `IQueryable<T>` — the query is not executed until you materialise it:

```csharp
// Filtered query — returns IQueryable<T>, not yet executed
var expensiveProducts = products.GetAll(p => p.Price > 100);

// Filtered and ordered — still deferred
var sorted = products.GetAll(
    p => p.Price > 100,
    q => q.OrderByDescending(p => p.Price)
);

// Materialise with ToListAsync
var result = await sorted.ToListAsync();
```

`GetAllAsync` materialises immediately and returns `List<T>`:

```csharp
// Executes the query and returns a list
var activeProducts = await products.GetAllAsync(p => !p.IsDeleted);

// With ordering
var orderedProducts = await products.GetAllAsync(
    p => p.CategoryId == categoryId,
    q => q.OrderBy(p => p.Name)
);
```

Use `GetAll` when you want to compose further (e.g. pagination, projection). Use `GetAllAsync` when you want results straight away.

### Looking up by ID

```csharp
// Integer primary key
var product = await products.GetByIdAsync(42);

// String primary key (e.g. GUID-based entities)
var tenant = await tenants.GetByIdAsync("a1b2c3d4-e5f6-7890-abcd-ef1234567890");

// Composite key
var orderItem = await orderItems.GetByIdAsync(orderId, productId);
```

All `GetByIdAsync` overloads use `DbSet<T>.FindAsync` internally, which checks the change tracker first before querying the database. If the entity is already tracked, no database query is made.

### AsQueryable

For full query control, use `AsQueryable()` to get the underlying `IQueryable<T>`:

```csharp
var topProducts = await products.AsQueryable()
    .Where(p => p.CategoryId == categoryId && !p.IsDeleted)
    .OrderByDescending(p => p.SalesCount)
    .Take(10)
    .ToListAsync();
```

### Batching with saveNow

By default, every repository method calls `SaveChangesAsync` immediately. Pass `saveNow: false` to batch multiple operations into a single round-trip:

```csharp
public class OrderService(IRepositoryManager repositoryManager)
{
    public async Task PlaceOrderAsync(OrderDto dto)
    {
        var orders = repositoryManager.GetRepository<Order>();
        var orderItems = repositoryManager.GetRepository<OrderItem>();
        var stockLevels = repositoryManager.GetRepository<StockLevel>();

        await repositoryManager.BeginTransactionAsync();
        try
        {
            var order = new Order { CustomerId = dto.CustomerId, Status = OrderStatus.Pending };
            await orders.AddAsync(order, saveNow: false);

            foreach (var line in dto.Items)
            {
                await orderItems.AddAsync(new OrderItem
                {
                    OrderId = order.Id,
                    ProductId = line.ProductId,
                    Quantity = line.Quantity
                }, saveNow: false);

                var stock = await stockLevels.GetByIdAsync(line.ProductId);
                stock!.Available -= line.Quantity;
                await stockLevels.UpdateAsync(stock, saveNow: false);
            }

            await repositoryManager.SaveChangesAsync();
            await repositoryManager.CommitTransactionAsync();
        }
        catch
        {
            await repositoryManager.RollbackTransactionAsync();
            throw;
        }
    }
}
```

This is the primary use case for `saveNow: false` — coordinating writes across multiple entity types in a single atomic operation. For batching a single entity type, prefer the range overloads (`AddRangeAsync`, `UpdateRangeAsync`, etc.) which handle this naturally.

**Nuance:** Audit fields (`CreatedById`, `CreatedUtc`, etc.) are populated at the point you call `AddAsync` or `UpdateAsync`, not when `SaveChangesAsync` runs. If there's a significant delay between the two, the audit timestamps will reflect when the repository method was called. This applies to both `AuditModel` and `LogModel` entities — `FillCreated` is called on any `BaseCreateModel` inheritor.

### Range operations

For adding, updating, or deleting multiple entities at once, use the range overloads:

```csharp
// Add a collection
var newProducts = new List<Product> { product1, product2, product3 };
var created = await products.AddRangeAsync(newProducts);

// Update a collection
foreach (var p in existingProducts)
    p.Price *= 1.1m; // 10% price increase

await products.UpdateRangeAsync(existingProducts);

// Soft-delete a collection
await products.SoftDeleteRangeAsync(discontinuedProducts);
```

The `AddAsync(IEnumerable<T>)` and `AddRangeAsync` overloads behave identically — both accept an `IEnumerable<T>` and return `List<T>`. Use whichever reads more clearly in context.

### Overriding the user ID

All write operations accept an optional `userId` parameter for audit purposes:

```csharp
// Attribute the change to a background job instead of the current user
await products.UpdateAsync(product, userId: "price-sync-job");

// Attribute creation to an import process
await products.AddAsync(product, userId: "csv-import");
```

This is useful for background services, data migrations, or any operation where `IUserInfo` either isn't available or doesn't represent the logical actor.

## Repository manager

### Accessing repositories

`IRepositoryManager` acts as a unit of work, providing access to a repository for any entity type:

```csharp
public class OrderService(IRepositoryManager repositoryManager)
{
    public async Task PlaceOrderAsync(Order order, List<OrderItem> items)
    {
        var orders = repositoryManager.GetRepository<Order>();
        var orderItems = repositoryManager.GetRepository<OrderItem>();

        await orders.AddAsync(order, saveNow: false);

        foreach (var item in items)
        {
            item.OrderId = order.Id;
            await orderItems.AddAsync(item, saveNow: false);
        }

        await repositoryManager.SaveChangesAsync();
    }
}
```

`GetRepository<T>()` creates the `IRepositoryContext<T>` on first access and caches it internally using a `ConcurrentDictionary`. Subsequent calls for the same entity type return the cached instance.

**Nuance:** `GetRepository<T>()` works for any class — there is no registration step for individual entity types. The repository is bound to your default context (the one registered with `AddCore`). To read or write a different context, use `For<TContext>()` — see [Multiple DbContexts](#multiple-dbcontexts).

### Transactions

For operations that must succeed or fail together, use explicit transactions:

```csharp
public class TransferService(IRepositoryManager repositoryManager)
{
    public async Task TransferAsync(int fromAccountId, int toAccountId, decimal amount)
    {
        var accounts = repositoryManager.GetRepository<Account>();

        await repositoryManager.BeginTransactionAsync();
        try
        {
            var from = await accounts.GetByIdAsync(fromAccountId);
            var to = await accounts.GetByIdAsync(toAccountId);

            from!.Balance -= amount;
            to!.Balance += amount;

            await accounts.UpdateAsync(from, saveNow: false);
            await accounts.UpdateAsync(to, saveNow: false);

            await repositoryManager.CommitTransactionAsync();
        }
        catch
        {
            await repositoryManager.RollbackTransactionAsync();
            throw;
        }
    }
}
```

`CommitTransactionAsync` calls `SaveChangesAsync` internally before committing, so you don't need to save manually. `RollbackTransactionAsync` discards every change waiting to be saved on that context.

**Nuance:** That includes changes made before the transaction began. Committing would have saved those too, so save them first if they must survive a rollback. A warning is logged when any are dropped.

**Nuance:** After a rollback, entities loaded earlier are no longer tracked. Load them again before changing them, or pass them to `UpdateAsync`. Changing one and calling `SaveChangesAsync` saves nothing.

**Nuance:** Only one transaction can be active at a time per `IRepositoryManager` instance. If a service that uses a transaction calls another that does too, they share it:

- An inner commit saves its changes. Only the outermost commit makes them permanent.
- An inner rollback cancels the whole transaction. The outer `CommitTransactionAsync` then throws, so roll back in the outer `catch` as usual.
- Every `BeginTransactionAsync` needs its own commit or rollback. If one is missing, nothing is saved and a warning is logged when the manager is disposed.

This includes package services. Sending an email inside a transaction writes its log to that transaction, so a rollback removes the log even though the email was sent.

**Nuance:** Calling `CommitTransactionAsync` or `RollbackTransactionAsync` without an active transaction throws `InvalidOperationException`.

## Multiple DbContexts

When your application hosts more than one `DbContext` — for example a central admin application that manages several other applications' databases — `IRepositoryManager.For<TContext>()` gives you a repository bound to a specific context. The parameterless `GetRepository<T>()` always targets your default context (the one registered with `AddCore`); `For<TContext>()` targets any other registered context. See [Setup — Multiple DbContexts](Setup.md#multiple-dbcontexts--managed-contexts) for registering the additional contexts.

### Reading and writing a managed context

```csharp
public class PortfolioAdminService(IRepositoryManager repositories)
{
    private readonly IRepositoryContext<Project> _projects =
        repositories.For<PortfolioDbContext>().GetRepository<Project>();

    public async Task<List<Project>> GetActiveAsync()
        => await _projects.GetAllAsync(p => !p.IsDeleted);
}
```

Repositories from `For<TContext>()` behave exactly like the default ones — audit fields, soft-delete, and pagination all work the same way. The only difference is which database they read and write.

When the context type is only known at runtime — for example when iterating a list of managed contexts — use the non-generic `For(Type)` overload instead. It behaves identically and shares the same cache, so `For(typeof(PortfolioDbContext))` and `For<PortfolioDbContext>()` return the same manager:

```csharp
foreach (var contextType in managedContextTypes)
{
    var audits = repositories.For(contextType).GetRepository<AuditEntry>();
    await audits.AddAsync(entry);
}
```

### Shared entity types

Some types exist in every context — `AuditEntry` (the audit trail) is the common example, since every `DataDbContext` has one. Name the context explicitly to disambiguate which database you mean:

```csharp
// Audit entries in the default (admin) database
var ownAudits = repositories.GetRepository<AuditEntry>();

// Audit entries in a managed application's database
var portfolioAudits = repositories.For<PortfolioDbContext>().GetRepository<AuditEntry>();
```

This is the main reason to reach for `For<TContext>()` explicitly — a shared type like `AuditEntry` is ambiguous unless you say which context owns the instance you want.

### Per-context transactions

Each context owns its own transaction. Begin, commit, and roll back on the manager for the context you're writing to:

```csharp
var portfolio = repositories.For<PortfolioDbContext>();

await portfolio.BeginTransactionAsync();
try
{
    await portfolio.GetRepository<Project>().AddAsync(project, saveNow: false);
    await portfolio.GetRepository<Milestone>().AddAsync(milestone, saveNow: false);
    await portfolio.CommitTransactionAsync();
}
catch
{
    await portfolio.RollbackTransactionAsync();
    throw;
}
```

**Nuance:** A transaction is scoped to a single context — it cannot span two databases, and there is no distributed transaction support. If one logical operation writes to both your default context and a managed context, each needs its own transaction and they commit independently. The manager returned by `For<TContext>()` is cached per context for the lifetime of the scope, so calling `For<PortfolioDbContext>()` again returns the same instance and the same in-progress transaction. Asking for the context a manager is already bound to returns that same manager, so it too shares the in-progress transaction rather than opening a second one on the same connection.

## Soft-delete and restore

### Soft-deleting

```csharp
await products.SoftDeleteAsync(product);
```

Sets `IsDeleted = true`, `DeletedById`, and `DeletedUtc`. The entity remains in the database. Any previous restore fields (`RestoredById`, `RestoredUtc`) are cleared.

### Restoring

```csharp
await products.RestoreAsync(product);
```

Sets `IsDeleted = false`, `RestoredById`, and `RestoredUtc`. Clears the deletion fields (`DeletedById`, `DeletedUtc`).

### Hard-deleting

```csharp
var success = await products.DeleteAsync(product);
```

Permanently removes the entity from the database. Returns `true` if the deletion succeeded. Unlike soft-delete, this is irreversible.

**Nuance:** Hard-delete does not accept a `userId` parameter — the current user is still recorded in the audit trail, but the entity itself is gone.

### Querying by soft-delete status

Use `FilterDeleted` to control which records are returned:

```csharp
// Only active (non-deleted) records — the most common case
var active = await products.AsQueryable()
    .FilterDeleted(DeletedQueryType.OnlyActive)
    .ToListAsync();

// Only soft-deleted records (e.g. for a "recycle bin" view)
var deleted = await products.AsQueryable()
    .FilterDeleted(DeletedQueryType.OnlyDeleted)
    .ToListAsync();

// All records regardless of status
var all = await products.AsQueryable()
    .FilterDeleted(DeletedQueryType.All)
    .ToListAsync();
```

**Nuance:** `FilterDeleted` has a generic constraint requiring `T : AuditModel`. It won't compile for entities that don't extend `AuditModel`. For non-`AuditModel` entities with an `IsDeleted` property, the repository's soft-delete operations still work (detected via reflection), but you'll need a manual `.Where(x => !x.IsDeleted)` filter instead.

**Nuance:** `FilterDeleted` is never applied automatically. Queries without it return both active and deleted records. If you always want active-only results, apply `FilterDeleted(DeletedQueryType.OnlyActive)` consistently.

### Soft-delete with non-AuditModel entities

The repository detects any `bool IsDeleted` property via reflection, so soft-delete works on any entity:

```csharp
public class Comment
{
    public int Id { get; set; }
    public string Text { get; set; }
    public bool IsDeleted { get; set; } // Detected by reflection
}

// This works — sets IsDeleted = true
await comments.SoftDeleteAsync(comment);
```

However, only `AuditModel` entities get the full audit fields (`DeletedById`, `DeletedUtc`, `RestoredById`, `RestoredUtc`). Non-`AuditModel` entities just have their `IsDeleted` flag toggled.

## Pagination

### From a queryable

```csharp
var page = await products.AsQueryable()
    .Where(p => !p.IsDeleted)
    .OrderBy(p => p.Name)
    .ToPagedListAsync(pageNumber: 1, pageSize: 20);
```

`ToPagedListAsync` executes two queries: a `COUNT(*)` for the total and a `Skip/Take` for the page data.

### Using the result

```csharp
public async Task<IActionResult> Index(int page = 1)
{
    var products = await _products.AsQueryable()
        .FilterDeleted(DeletedQueryType.OnlyActive)
        .OrderBy(p => p.Name)
        .ToPagedListAsync(page, pageSize: 25);

    // products.Items       — IReadOnlyList<Product> for this page
    // products.TotalCount  — total matching records across all pages
    // products.TotalPages  — calculated from TotalCount / PageSize
    // products.PageNumber  — current page (1-based)
    // products.PageSize    — items per page
    // products.HasNextPage — true if more pages exist
    // products.HasPreviousPage — true if not on the first page
    // products.IsFirstPage — true if on page 1
    // products.IsLastPage  — true if on the last page

    return View(products);
}
```

`PagedList<T>` implements `IReadOnlyList<T>`, so you can iterate it directly, index into it, or use it in `foreach` loops:

```csharp
@foreach (var product in Model) // Model is PagedList<Product>
{
    <p>@product.Name — @product.Price</p>
}

<nav>
    @if (Model.HasPreviousPage)
    {
        <a href="?page=@(Model.PageNumber - 1)">Previous</a>
    }
    @if (Model.HasNextPage)
    {
        <a href="?page=@(Model.PageNumber + 1)">Next</a>
    }
</nav>
```

### In-memory pagination

For collections already in memory, use the synchronous overload:

```csharp
var allItems = GetCachedProducts(); // IEnumerable<Product>
var page = allItems.ToPagedList(pageNumber: 2, pageSize: 10);
```

The in-memory overload materialises the collection once, counts it, then paginates. There's also a synchronous `IQueryable<T>` overload if you need sync database pagination.

### Edge cases

- **Page number too high:** If `pageNumber` exceeds `TotalPages`, it auto-clamps to the last valid page rather than returning an empty result.
- **Page number too low:** `pageNumber < 1` throws `ArgumentOutOfRangeException`.
- **Page size too low:** `pageSize < 1` throws `ArgumentOutOfRangeException`.
- **Empty results:** If the query returns zero records, `TotalPages` is 0, `PageNumber` is clamped to 1, and `Items` is empty.

## Audit trail

### How it works

Every call to `SaveChangesAsync` on a `DataDbContext` (or any subclass) automatically creates audit trail entries. The audit service inspects EF Core's change tracker and records:

- **Create** — all non-null property values as JSON
- **Update** — only modified properties with their old and new values
- **SoftDelete** — detected when `IsDeleted` changes from `false` to `true`
- **Restore** — detected when `IsDeleted` changes from `true` to `false`
- **Delete** — permanent deletion, with old and new values for modified properties

This happens transparently — there is no additional code to write. Most entities tracked by EF Core are audited, with two exceptions:

- **`LogModel` inheritors** — create is skipped (the log *is* its own audit trail), hard delete is logged, and any attempt to update, soft-delete, or restore throws `InvalidOperationException`.
- **`AuditEntry`** — create and hard delete are both skipped (housekeeping), and any attempt to update, soft-delete, or restore throws `InvalidOperationException`.

### Querying the audit trail

Audit entries are stored in the `AuditEntries` DbSet on your context:

```csharp
public class AuditController(AppDbContext context) : Controller
{
    public async Task<IActionResult> History(string tableName)
    {
        var entries = await context.AuditEntries
            .Where(a => a.TableName == tableName)
            .OrderByDescending(a => a.AuditDate)
            .Take(50)
            .ToListAsync();

        return View(entries);
    }

    public async Task<IActionResult> UserActivity(string userId)
    {
        var entries = await context.AuditEntries
            .Where(a => a.UserId == userId)
            .OrderByDescending(a => a.AuditDate)
            .ToPagedListAsync(pageNumber: 1, pageSize: 20);

        return View(entries);
    }
}
```

### AuditEntry structure

Each `AuditEntry` records:

| Property | Description |
|----------|-------------|
| `Id` | GUID-based primary key |
| `Action` | `AuditAction` enum — `Create`, `Update`, `SoftDelete`, `Delete`, `Restore` |
| `AuditDate` | UTC timestamp of when the action occurred |
| `UserId` | Context-level user — the ambient `IUserInfo.UserId` the saving context resolved, or `"<NONE>"` when it has no identity |
| `UserName` | Display name of the context-level user |
| `ActionUserId` | The id the repository stamped on the entity for this action (`CreatedById`/`LastModifiedById`/`DeletedById`/`RestoredById`); `null` when nothing was stamped |
| `SourceApplication` | Name of the application that wrote the entry (from `AddCore(applicationName)`); `null` if unset |
| `IsActionIdPreferred` | `true` when `ActionUserId` is the more accurate actor and differs from `UserId` |
| `TableName` | The database table affected |
| `EntityKey` | JSON-serialised primary key of the affected entity |
| `ActionData` | JSON-serialised change data |

### Context user vs action user

Each entry records **two** actors, captured at different layers:

- **`UserId` / `UserName`** — the *context-level* user. `DataDbContext` resolves the ambient `IUserInfo` from the application service provider when it saves, so this is the authenticated user if one is available, or `"<NONE>"` if the context has no identity.
- **`ActionUserId`** — the *operation-level* actor. This is the id the repository/manager layer stamped onto the entity itself for this action (`CreatedById` on create, `LastModifiedById` on update, `DeletedById` on soft-delete, `RestoredById` on restore). It reflects any explicit `userId` override passed to the repository, and is populated even when the entity was written through a context with no identity.

`ActionUserId` is `null` for entities that don't extend `AuditModel`/`LogModel`, and for hard deletes (there is no stamped field to read).

**Why two?** They can legitimately diverge — for example when the context has no identity but the repository stamped a real user, or when an explicit `userId` (a background job, an admin acting on behalf of someone, `System__ID`) was passed to the write. `IsActionIdPreferred` flags exactly this case: it is `true` when `ActionUserId` holds a usable id (populated, and not `"<NONE>"`) that differs from `UserId`, telling a reader that `ActionUserId` is the more accurate actor. When it is `false`, `UserId` is authoritative.

**Nuance:** `ActionUserId` stores an id only — there is no action username. When `IsActionIdPreferred` is `true`, resolve the display name yourself from that id against your user store; `UserName` always reflects the context-level user.

### Distinguishing applications

When more than one application writes to the same database, set each application's name so its entries are attributable:

```csharp
builder.Services.AddCore<AppDbContext>(applicationName: "AdminPortal");
```

Every entry that application writes carries `SourceApplication = "AdminPortal"`. A reader can then tell which application produced a record — and therefore whether its `UserId`/`ActionUserId` resolve against that application's user store rather than coincidentally matching an unrelated user with the same id. Applications that don't set a name write `SourceApplication` as `null`. See [Setup](Setup.md#addcore--service-registration) for the parameter.

### Searching the trail with QueryAuditEntries

`IRepositoryManager.QueryAuditEntries` builds a composable, untracked query over the audit trail. Because it extends the manager, you choose the database: the default context, or a managed one via `For<TContext>()`.

```csharp
public class AuditSearchService(IRepositoryManager repositories)
{
    // A user's activity across the default database, newest first, paginated
    public async Task<PagedList<AuditEntry>> ForUserAsync(string userId, int page)
    {
        var query = repositories.QueryAuditEntries(
            new AuditEntryExtensions.AuditEntryTrailSearch(KeyIsUserId: true, SearchKey: userId),
            search: null,
            action: null,
            appName: null);

        return await query
            .OrderByDescending(a => a.AuditDate)
            .ToPagedListAsync(page, pageSize: 25);
    }

    // Hard deletes against the Products table in a managed database, filtered by application
    public async Task<List<AuditEntry>> ProductDeletionsAsync()
    {
        var query = repositories.For<PortfolioDbContext>().QueryAuditEntries(
            new AuditEntryExtensions.AuditEntryTrailSearch(KeyIsUserId: false, SearchKey: "Products"),
            search: null,
            action: AuditAction.Delete,
            appName: "AdminPortal");

        return await query.OrderByDescending(a => a.AuditDate).ToListAsync();
    }
}
```

The search has one primary axis, set by `AuditEntryTrailSearch`:

- **By user** (`KeyIsUserId: true`) — matches the **effective actor**: entries where `IsActionIdPreferred` is `true` match on `ActionUserId`, otherwise on `UserId`. The optional `search` term then filters on `TableName`/`EntityKey`.
- **By table** (`KeyIsUserId: false`) — matches `TableName`. The optional `search` term filters on the effective actor id, `UserName`, and `EntityKey`.

`action` and `appName` narrow the results further when supplied. The method returns an unordered `IQueryable<AuditEntry>` — apply your own `OrderBy` and pagination.

**Nuance:** Because the by-user axis matches the *effective* actor, an entry where the searched user was the context user but an override was preferred (so `IsActionIdPreferred` is `true` and `ActionUserId` differs) is **not** returned for that user — it is attributed to the override actor instead.

### Reading ActionData

For **Create** actions, `ActionData` contains all non-null property values:

```json
{"Id": 42, "Name": "Widget", "Price": 9.99, "CategoryId": 3, "CreatedById": "user-1"}
```

For **Update**, **SoftDelete**, **Delete**, and **Restore** actions, `ActionData` contains only modified properties with before/after values:

```json
{"Price": {"From": 9.99, "To": 12.99}, "LastModifiedById": {"From": "user-1", "To": "user-2"}}
```

Secret values appear as `[redacted]`, so you can see that one changed but not what it was:

```json
{"SecretKey": {"From": "[redacted]", "To": "[redacted]"}}
```

See [Setup — Keeping secrets out of the audit trail](Setup.md#keeping-secrets-out-of-the-audit-trail).

**Nuance:** redaction applies when an entry is written. Entries already in the table keep their values. The primary key is always recorded in `EntityKey`, so never use a secret as a key.

**Nuance:** If JSON serialisation fails for an entity (e.g. circular references), `ActionData` is set to `null` rather than throwing. The audit entry is still created — you just won't have the change data.

### Reading EntityKey

`EntityKey` records the primary key of the entity the action was performed against, as a JSON object keyed by property name. This lets you trace the full history of a single entity rather than a whole table.

For a single-key entity:

```json
{"Id": "3f9c1b7a-..."}
```

For a composite-key entity (e.g. a join table):

```json
{"ThreadId": "abc", "UserId": "xyz"}
```

The format is uniform — single keys are wrapped in the same JSON object as composite keys, and properties are ordered by the key definition so the value is stable across saves. Because `EntityKey` is only meaningful within a table, query it alongside `TableName` (the two are covered by a composite index):

```csharp
var history = await context.AuditEntries
    .Where(a => a.TableName == "Products" && a.EntityKey == "{\"Id\":\"42\"}")
    .OrderByDescending(a => a.AuditDate)
    .ToListAsync();
```

**Nuance:** For **Create** actions the key is captured *after* the save completes, so database-generated keys (e.g. identity columns) are populated. As with `ActionData`, if key serialisation fails or the entity is keyless, `EntityKey` is set to `null` rather than throwing.

### Two-phase audit for creates

Create actions are logged in two phases. During the first `SaveChangesAsync`, the entity doesn't yet have its database-generated ID. The audit service defers create entries, then after the main save completes, it logs them with the now-available IDs and calls `SaveChangesAsync` a second time. This means a single `SaveChangesAsync` call may result in two actual database writes when new entities are being created.

## Entity model hierarchy

JC.Core provides a three-level base class hierarchy for entities:

```
BaseCreateModel          — creation fields only
├── LogModel             — immutable log entities
└── AuditModel           — full lifecycle auditing
```

Choose the right base class based on your entity's lifecycle:

- **`AuditModel`** — for entities that are created, updated, soft-deleted, and restored. The most common choice. All lifecycle fields are populated automatically by the repository.
- **`LogModel`** — for entities that are written once and never modified. The audit service enforces this at the data layer — any attempt to update, soft-delete, or restore throws `InvalidOperationException`.
- **`BaseCreateModel`** — **never extend this directly.** It is an internal base class that exists solely to share creation fields between `LogModel` and `AuditModel`. Always use `LogModel` or `AuditModel` instead. Inheriting from `BaseCreateModel` directly bypasses the audit service's immutability enforcement and type discrimination — the entity won't be recognised as either a log or an auditable entity, leading to unpredictable audit behaviour.
- **No base class** — entities without a base class still work with the repository pattern. They just don't get automatic audit field population. Soft-delete works if the entity has a `bool IsDeleted` property.

### Using LogModel

```csharp
public class EmailLog : LogModel
{
    public string Id { get; set; }
    public string Recipient { get; set; }
    public string Subject { get; set; }
    public bool Success { get; set; }
}
```

`LogModel` entities behave like any other entity on creation — `AddAsync` populates `CreatedById` and `CreatedUtc`, and an audit entry is *not* created (the log is its own record). The enforcement kicks in on subsequent operations:

```csharp
// This works — creates the log entry
await emailLogs.AddAsync(log);

// This works — permanently removes the log entry, and an audit entry IS logged for the deletion
await emailLogs.DeleteAsync(log);

// These all throw InvalidOperationException at SaveChangesAsync:
await emailLogs.UpdateAsync(log);           // "Cannot perform 'Update' on a LogModel entity"
await emailLogs.SoftDeleteAsync(log);       // "Cannot perform 'SoftDelete' on a LogModel entity"
await emailLogs.RestoreAsync(log);          // "Cannot perform 'Restore' on a LogModel entity"
```

**Nuance:** The `InvalidOperationException` is thrown by the audit service during `SaveChangesAsync`, not by the repository method itself. If you're batching with `saveNow: false`, the exception occurs when you eventually call `SaveChangesAsync` or `CommitTransactionAsync`.

## Background jobs

JC.Core defines the `IBackgroundJob` interface and provides two built-in cleanup jobs. The interface lives in JC.Core so any package can declare jobs — execution is handled by JC.BackgroundJobs (or custom hosting) in the consuming application.

### Defining a background job

```csharp
public class MyCleanupJob : IBackgroundJob
{
    public async Task ExecuteAsync(CancellationToken cancellationToken = default)
    {
        // Job logic here — no looping, no lifecycle management
        // The hosting infrastructure handles scheduling and error recovery
    }
}
```

Implementations should contain only the job's work. Looping, error handling, and lifecycle management are handled by the hosting infrastructure (JC.BackgroundJobs).

### Built-in jobs

#### AuditCleanupJob

`AuditCleanupJob<TContext>` deletes audit entries in `TContext`'s database older than the configured retention period. When `RetentionRecordsPerTable` is enabled (the default), the newest `MinimumRetentionRecords` expired entries are kept for each table. When disabled, that number is kept across all tables together. The rest are deleted oldest first, up to `AuditCleanupChunkingValue` per run. A non-generic `AuditCleanupJob` is also provided that targets your default context.

#### SoftDeleteCleanupJob

`SoftDeleteCleanupJob<TContext>` hard-deletes soft-deleted entities in `TContext` that have been in the "deleted" state longer than the configured retention period. Automatically discovers all entity types in the context model that extend `AuditModel` or have a `bool IsDeleted` property. For `AuditModel` entities, the job filters by `DeletedUtc` directly in the database query. For non-`AuditModel` entities with an `IsDeleted` property, it builds an expression tree so EF Core translates the filter to SQL. Respects the blacklist to skip specific entity types. A non-generic `SoftDeleteCleanupJob` is also provided that targets your default context.

See [Setup — ConfigureCoreBackgroundJobs](Setup.md#configurecorebackgroundjobs--background-job-options) for all configuration options and defaults.

**Nuance:** `ConfigureCoreBackgroundJobs` only configures the options — it does not register the jobs themselves. The consuming application must register the jobs with JC.BackgroundJobs (or its own hosting infrastructure) for them to execute — the non-generic form for your default context, or a closed generic form (e.g. `AuditCleanupJob<AppDbContext>`) for a managed context.

## DateTime extensions

### Relative time

```csharp
var createdAt = new DateTime(2026, 3, 8, 10, 0, 0, DateTimeKind.Utc);

createdAt.ToRelativeTime(); // "3 hours ago" (if current UTC time is 13:00)
```

Handles both past and future dates:

```csharp
DateTime.UtcNow.AddMinutes(-30).ToRelativeTime();  // "30 minutes ago"
DateTime.UtcNow.AddDays(-1).ToRelativeTime();       // "yesterday"
DateTime.UtcNow.AddDays(1).ToRelativeTime();         // "tomorrow"
DateTime.UtcNow.AddMonths(-3).ToRelativeTime();      // "3 months ago"
DateTime.UtcNow.AddSeconds(-10).ToRelativeTime();    // "just now"
```

**Nuance:** `ToRelativeTime` compares against `DateTime.UtcNow`. If you pass a local time without converting to UTC first, the relative calculation will be off by your timezone offset.

### Friendly date

```csharp
var date = new DateTime(2026, 3, 8);
date.ToFriendlyDate(); // "Sunday 8 March 2026" (using current culture)

// With explicit culture
date.ToFriendlyDate(new CultureInfo("fr-FR")); // "dimanche 8 mars 2026"
```

### Age calculation

```csharp
var dob = new DateTime(1990, 6, 15);
dob.Age(); // 35 (if today is 8 March 2026 — birthday hasn't occurred yet this year)
```

Correctly accounts for whether this year's birthday has already passed.

## String extensions

### Truncate

```csharp
"A long product description that goes on and on".Truncate(20);
// "A long product descr..."  (20 chars + suffix)

"Short".Truncate(20);
// "Short" (unchanged — within limit)

"Hello World".Truncate(8, suffix: "…");
// "Hello Wo…"  (8 chars + suffix)
```

The suffix is appended after `maxLength` characters, so the total returned length is `maxLength + suffix.Length`.

### Slug

```csharp
"Hello World!".ToSlug();           // "hello-world"
"My Blog Post (2026)".ToSlug();    // "my-blog-post-2026"
"  Multiple   Spaces  ".ToSlug();  // "multiple-spaces"
```

Lowercases, replaces non-alphanumeric characters with hyphens, collapses consecutive hyphens, and trims leading/trailing hyphens.

Because the split happens on non-alphanumeric characters, PascalCase input has no word boundaries to break on and collapses into a single word. Pass `normaliseToDisplayName: true` — or use the `ToNormalisedSlug()` alias — to insert those word breaks first:

```csharp
"MyText".ToSlug();            // "mytext"
"MyText".ToSlug(true);        // "my-text"
"MyText".ToNormalisedSlug();  // "my-text"

"CompletedSuccessfully".ToNormalisedSlug(); // "completed-successfully"
"XMLParser".ToNormalisedSlug();             // "xml-parser"
```

This is useful for turning enum member names or type names into route segments. Input that already contains spaces or underscores produces the same result either way, since those characters are already treated as separators:

```csharp
"PENDING_APPROVAL".ToSlug();            // "pending-approval"
"PENDING_APPROVAL".ToNormalisedSlug();  // "pending-approval"
```

Digits are left attached when slugifying, so `"Version2".ToNormalisedSlug()` gives "version2" rather than "version-2". Slugs are usually persisted in URLs, so the display name normaliser's [digit splitting](#digits) is deliberately not applied here.

### Title case

```csharp
"hello world".ToTitleCase();                           // "Hello World"
"the quick brown fox".ToTitleCase(new CultureInfo("en-GB")); // "The Quick Brown Fox"
```

### Display name

Turns an identifier-style string into human-readable text — the same normaliser used by [`ToDisplayName()` on enums](#display-name-1):

```csharp
"MyText".ToDisplayName();           // "My Text"
"InProgress".ToDisplayName();       // "In Progress"
"user_first_name".ToDisplayName();  // "User First Name"
"PENDING_APPROVAL".ToDisplayName(); // "Pending Approval"
```

Underscores, hyphens, full stops and whitespace all separate words. Runs of them collapse to a single space and any at either end are dropped, so untidy input still comes out clean:

```csharp
"my-text".ToDisplayName();          // "My Text"
"first.name".ToDisplayName();       // "First Name"
"user-first_name".ToDisplayName();  // "User First Name"
"  spaced__out_ ".ToDisplayName();  // "Spaced Out"
```

Punctuation outside that set is left where it is, so a flags enum's `"Read, Write"` keeps its comma.

#### Acronyms

Casing is only flattened when the input contains no lowercase letter at all. Mixed-case input keeps its inner casing, so acronyms survive:

```csharp
"XMLParser".ToDisplayName();       // "XML Parser"
"HTTPSConnection".ToDisplayName(); // "HTTPS Connection"
"UserID".ToDisplayName();          // "User ID"
"PDF Export".ToDisplayName();      // "PDF Export"
"Order ID".ToDisplayName();        // "Order ID"
```

An unbroken uppercase run carries no word boundary to split on, so it cannot be recovered — `"XMLEXPORT"` gives "Xmlexport".

#### Reference codes

A hyphen or full stop flanked on both sides by a digit or a capital belongs to the token around it rather than separating words. That token is then carried across verbatim, which keeps versions, dates and reference codes intact:

```csharp
"26.4".ToDisplayName();             // "26.4"
"BT.23.9".ToDisplayName();          // "BT.23.9"
"2024-01-15".ToDisplayName();       // "2024-01-15"
"UTF-8".ToDisplayName();            // "UTF-8"
"X-Ray".ToDisplayName();            // "X-Ray"
"referenceBT.23.9".ToDisplayName(); // "Reference BT.23.9"
"Version1.2Beta".ToDisplayName();   // "Version 1.2 Beta"
```

A lowercase letter on either side makes the character an ordinary separator again, which is why `"my-text"` and `"first.name"` still split. The rule keys on capitals rather than on words, so an all-caps pair such as `"PENDING-APPROVAL"` or `"CONFIG.VALUE"` is read as a code and preserved too — write those as `"Pending-Approval"` or `"PENDING_APPROVAL"` if you want them split.

#### Digits

By default a digit next to a letter starts a new word. Pass `splitDigits: false` to leave digits attached to the word they follow:

```csharp
"Address1".ToDisplayName();       // "Address 1"
"Version2Point0".ToDisplayName(); // "Version 2 Point 0"
"UTF8Encoding".ToDisplayName();   // "UTF 8 Encoding"

"Address1".ToDisplayName(splitDigits: false);     // "Address1"
"UTF8Encoding".ToDisplayName(splitDigits: false); // "UTF8 Encoding"
```

Adjacent digits stay together either way, so `"Base64Encode"` gives "Base 64 Encode" rather than "Base 6 4 Encode".

#### Limits

This is for identifiers, not prose — every word is capitalised, so `"order of operations"` becomes "Order Of Operations". Use `ToTitleCase()` when the input is already readable text.

Word boundaries come from casing alone, so a lowercase prefix on an acronym cannot be detected and `"iOS App"` gives "I OS App". Use a `[Description]` attribute on the enum member where the exact text matters.

### Mask

```csharp
"john@example.com".Mask(4);  // "john*************"
"secret123".Mask(3);          // "sec******"
"ab".Mask(5);                  // "ab" (shorter than visibleChars — returned as-is)
```

Keeps the first `visibleChars` characters visible and replaces the rest with asterisks.

## Enum extensions

### Display name

Converts enum values to human-readable text, supporting PascalCase and SCREAMING_CASE and preserving acronyms:

```csharp
public enum OrderStatus
{
    PendingApproval,       // PascalCase
    InProgress,
    CompletedSuccessfully,
    XMLExport,             // Acronym prefix
    PENDING_APPROVAL       // SCREAMING_CASE
}

OrderStatus.PendingApproval.ToDisplayName();       // "Pending Approval"
OrderStatus.InProgress.ToDisplayName();            // "In Progress"
OrderStatus.CompletedSuccessfully.ToDisplayName(); // "Completed Successfully"
OrderStatus.XMLExport.ToDisplayName();             // "XML Export"
OrderStatus.PENDING_APPROVAL.ToDisplayName();      // "Pending Approval"
```

Underscores become spaces, PascalCase word boundaries become spaces, and each word is capitalised. Members whose names contain no lowercase letter have their trailing letters lowercased, which is what turns `PENDING_APPROVAL` into "Pending Approval"; anything mixed-case keeps its inner casing, which is what lets `XMLExport` keep its acronym.

A digit next to a letter starts a new word by default. Pass `splitDigits: false` to leave it attached:

```csharp
public enum ReportFormat
{
    Base64Encode,
    Version2Point0
}

ReportFormat.Base64Encode.ToDisplayName();                     // "Base 64 Encode"
ReportFormat.Version2Point0.ToDisplayName();                   // "Version 2 Point 0"
ReportFormat.Version2Point0.ToDisplayName(splitDigits: false); // "Version2 Point0"
```

Where the normaliser cannot produce the text you need — an unbroken uppercase run such as `XMLEXPORT`, or a lowercase-prefixed acronym such as `iOSExport` — use a `[Description]` attribute instead:

```csharp
public enum ExportFormat
{
    [Description("XMLEXPORT (legacy)")]
    XMLEXPORT
}

ExportFormat.XMLEXPORT.GetDescription(); // "XMLEXPORT (legacy)"
```

The full rule set, including how reference codes such as `BT.23.9` are handled, is covered under [`ToDisplayName()` on strings](#display-name).

### Description attribute

Reads the `[Description]` attribute if present, otherwise falls back to `ToDisplayName()`:

```csharp
public enum PaymentMethod
{
    [Description("Credit or debit card")]
    Card,

    [Description("Bank transfer (BACS)")]
    BankTransfer,

    DirectDebit // No description attribute
}

PaymentMethod.Card.GetDescription();         // "Credit or debit card"
PaymentMethod.BankTransfer.GetDescription(); // "Bank transfer (BACS)"
PaymentMethod.DirectDebit.GetDescription();  // "Direct Debit" (falls back to ToDisplayName)
```

### Safe parsing

```csharp
var status = EnumExtensions.TryParse<OrderStatus>("inprogress");
// OrderStatus.InProgress (case-insensitive)

var unknown = EnumExtensions.TryParse<OrderStatus>("invalid", defaultValue: OrderStatus.PendingApproval);
// OrderStatus.PendingApproval (fallback)

var empty = EnumExtensions.TryParse<OrderStatus>(null);
// OrderStatus.PendingApproval (default(OrderStatus))
```

**Nuance:** `TryParse` is a static method, not an extension method. Call it as `EnumExtensions.TryParse<T>(value)`.

### Listing all options

Returns every member of the enum as a `List<EnumOption>` — a `readonly record struct` holding the member's `Name` and integer `Value`:

```csharp
var options = default(OrderStatus).GetAllOptions();
// EnumOption { Name = PendingApproval, Value = 0 }
// EnumOption { Name = InProgress, Value = 1 }
// EnumOption { Name = CompletedSuccessfully, Value = 2 }
// EnumOption { Name = XMLExport, Value = 3 }
// EnumOption { Name = PENDING_APPROVAL, Value = 4 }

foreach (var option in options)
    Console.WriteLine($"{option.Name} = {option.Value}");
```

Because it is a record struct, it deconstructs and compares by value:

```csharp
foreach (var (name, value) in options)
    Console.WriteLine($"{name} = {value}");
```

Useful for populating dropdowns or select lists. Call on `default(T)` since the instance value is ignored.

`Name` is the raw member name, not display text — pipe it through [`ToDisplayName()`](#display-name) if you are rendering it:

```csharp
var items = default(OrderStatus).GetAllOptions()
    .Select(o => (Text: o.Name.ToDisplayName(), Value: o.Value))
    .ToList();
// ("Pending Approval", 0), ("In Progress", 1), ("Completed Successfully", 2), ...
```

If you are building `<select>` options in an ASP.NET Core app, `DropdownHelper.FromEnum<T>()` in JC.Web does this for you and applies `ToDisplayName` already.

## Helpers

### ColourHelper

Generates UI colour variants from a hex colour:

```csharp
// Lighten a colour for hover states (40% lighter)
ColourHelper.HoverColour("#3498DB"); // "#70B7E6"

// Determine black or white font colour for a background
ColourHelper.FontColour("#3498DB"); // "#ffffff" (white — dark background)
ColourHelper.FontColour("#F1C40F"); // "#000000" (black — light background)
```

`FontColour` uses the W3C relative luminance formula (`0.2126R + 0.7152G + 0.0722B`). Returns black if luminance exceeds 0.5, white otherwise.

**Nuance:** Both methods expect a `#RRGGBB` hex string. They do not validate input — passing a malformed string will throw.

### CountryHelper

Provides ISO 3166-1 country data derived from .NET's `CultureInfo` and `RegionInfo`:

```csharp
// Get all countries (cached after first call)
var countries = CountryHelper.GetCountries();
// [Country("AF", "Afghanistan"), Country("AL", "Albania"), ...]

// For dropdown binding — Dictionary<Code, Name>
var dropdown = CountryHelper.GetCountriesDictionary();
// {"AF": "Afghanistan", "AL": "Albania", ...}

// Look up by code
CountryHelper.GetCountryName("GB"); // "United Kingdom"

// Look up by name
CountryHelper.GetCountryCode("United Kingdom"); // "GB"
```

Results are cached after the first call. The list is derived from all specific cultures in the runtime, so the available countries depend on the .NET runtime's culture data.

**Nuance:** You can pass an `ILogger` to `GetCountries()` to log warnings for cultures that fail to create a `RegionInfo`. This is optional — without it, failed cultures are silently skipped.

### Culture

`CoreHelpers.Culture` is the culture set at [start-up](Setup.md#configureculture--application-culture), for formatting a value the same way wherever the code runs:

```csharp
public class InvoiceFormatter
{
    public string DueDate(Invoice invoice) => invoice.DueDate.ToString("d", CoreHelpers.Culture);
}
```

`ConfigureCulture` also makes it the default for the application's threads, so `ToString("d")` alone gives the same result unless something has set a culture explicitly, as request localisation does.

**Nuance:** use it for display only. Values another system or a later request will parse, such as claims, should use `CultureInfo.InvariantCulture`.

### ConstHelper

Discovers all `const` fields on a type using reflection:

```csharp
public class AppRoles : SystemRoles
{
    public const string Editor = nameof(Editor);
    public const string EditorDesc = "Can create and edit content.";
}

var consts = ConstHelper.GetAllConsts<AppRoles>();
// {
//   "SystemAdmin": "SystemAdmin",
//   "SystemAdminDesc": "Full system administrator...",
//   "Admin": "Admin",
//   "AdminDesc": "Administrator with access...",
//   "Editor": "Editor",
//   "EditorDesc": "Can create and edit content."
// }
```

Finds `const` fields at all access levels (public, private, protected) including inherited fields. Excludes `static readonly` fields — only true compile-time constants.

Nothing in the suite consumes this — it exists for applications that need to discover constants on a type at runtime. JC.Identity's role seeding looks similar but does not use it: `SystemRoles.GetAllRoles<T>()` reflects separately, over public constants only, and pairs each with its `{Name}Desc` partner.
