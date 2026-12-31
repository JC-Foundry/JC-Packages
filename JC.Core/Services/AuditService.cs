using System.Text.Json;
using JC.Core.Data;
using JC.Core.Enums;
using JC.Core.Extensions;
using JC.Core.Models;
using JC.Core.Models.Auditing;
using JC.Core.Models.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace JC.Core.Services;

/// <summary>
/// Internal service for creating audit trail entries from tracked entity changes.
/// Constructed directly by DbContext implementations during <c>SaveChangesAsync</c> —
/// not registered in DI.
/// </summary>
internal class AuditService
{
    private const string RedactedValue = "[redacted]";

    private readonly IDataDbContext _context;
    private readonly string _userId;
    private readonly string _userName;
    private readonly string? _sourceApplication;
    private readonly List<(Type EntityType, string Property)> _redacted = [];

    /// <param name="context">The data context whose audit entries are being written.</param>
    /// <param name="appServices">
    /// The application (scoped) service provider, used to resolve the ambient <see cref="IUserInfo"/>
    /// and <see cref="CoreAuditOptions"/>. May be <c>null</c> — the audit trail then falls back to
    /// <see cref="IUserInfo.MissingUserInfoId"/> and a <c>null</c> source application.
    /// </param>
    /// <param name="explicitUserInfo">
    /// A known <see cref="IUserInfo"/> supplied by the context (e.g. an identity-aware context that
    /// already holds one). Takes precedence over resolving from <paramref name="appServices"/>.
    /// </param>
    internal AuditService(IDataDbContext context, IServiceProvider? appServices, IUserInfo? explicitUserInfo = null)
    {
        _context = context;

        var userInfo = explicitUserInfo ?? appServices?.GetService<IUserInfo>();
        _userId = userInfo?.UserId ?? IUserInfo.MissingUserInfoId;
        _userName = userInfo?.Username ?? IUserInfo.MissingUserInfoId;

        var options = appServices?.GetService<IOptions<CoreAuditOptions>>()?.Value;
        _sourceApplication = options?.ApplicationName;
        if (options != null)
            _redacted.AddRange(options.RedactedProperties);
    }

    /// <summary>
    /// Redacts properties a context knows to be secret, whatever the application has configured.
    /// </summary>
    internal void Redact(Type entityType, params string[] propertyNames)
        => _redacted.AddRange(propertyNames.Select(name => (entityType, name)));

    /// <summary>
    /// Inspects the <see cref="ChangeTracker"/> for non-create changes (updates, deletes)
    /// and logs them immediately. Returns pending create entries so they can be logged
    /// <b>after</b> <c>SaveChangesAsync</c> when database-generated IDs are available.
    /// </summary>
    /// <param name="changeTracker">The change tracker to inspect.</param>
    /// <returns>Entity entries that were <see cref="EntityState.Added"/> — call <see cref="ProcessCreatesAsync"/> after save.</returns>
    internal async Task<List<EntityEntry>> ProcessChangesAsync(ChangeTracker changeTracker)
    {
        var entries = changeTracker.Entries()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .ToList();

        var pendingCreates = new List<EntityEntry>();

        foreach (var entry in entries)
        {
            var action = ResolveAction(entry);
            if (action is null)
                continue;

            var isLogModel = entry.Entity is LogModel;
            var isAuditEntry = entry.Entity is AuditEntry;

            if (isLogModel || isAuditEntry)
            {
                switch (action)
                {
                    case AuditAction.Create:
                        // These entities are their own audit trail — skip audit entry creation
                        continue;
                    case AuditAction.Delete:
                        // Hard delete of a log is significant — log it
                        // Hard delete of audit entries is housekeeping — skip silently
                        if (isAuditEntry) continue;
                        break;
                    default:
                        // Update, SoftDelete, Restore — immutable once written
                        var entityType = isAuditEntry ? "AuditEntry" : "LogModel";
                        throw new InvalidOperationException(
                            $"Cannot perform '{action}' on a {entityType} entity ({entry.Metadata.GetTableName()}). " +
                            $"{entityType} entities are immutable — only creation and hard deletion are permitted.");
                }
            }

            if (action == AuditAction.Create)
            {
                pendingCreates.Add(entry);
                continue;
            }

            var tableName = entry.Metadata.GetTableName() ?? entry.Entity.GetType().Name;
            var entityKey = SerializeKey(entry);
            var data = SerializeChanges(entry, action.Value);
            var actionUserId = ResolveActionUserId(entry.Entity, action.Value);
            await LogAsync(action.Value, tableName, entityKey, data, actionUserId);
        }

        return pendingCreates;
    }

    /// <summary>
    /// Logs audit entries for created entities after <c>SaveChangesAsync</c> has completed
    /// and database-generated IDs are available.
    /// </summary>
    /// <param name="pendingCreates">The entity entries returned by <see cref="ProcessChangesAsync"/>.</param>
    internal async Task ProcessCreatesAsync(List<EntityEntry> pendingCreates)
    {
        foreach (var entry in pendingCreates)
        {
            var tableName = entry.Metadata.GetTableName() ?? entry.Entity.GetType().Name;
            var entityKey = SerializeKey(entry);
            var data = SerializeChanges(entry, AuditAction.Create);
            var actionUserId = ResolveActionUserId(entry.Entity, AuditAction.Create);
            await LogAsync(AuditAction.Create, tableName, entityKey, data, actionUserId);
        }
    }

    private async Task LogAsync(AuditAction action, string tableName, string? entityKey, string? data, string? actionUserId)
    {
        var entry = new AuditEntry
        {
            Action = action,
            // Lengths mirror AuditEntryMapping, which is what actually shapes the columns —
            // fluent configuration wins over the model's attributes, so these must follow it.
            TableName = tableName.Truncate(256, string.Empty),
            EntityKey = entityKey?.Truncate(512, string.Empty),
            UserId = _userId.Truncate(256, string.Empty),
            UserName = _userName.Truncate(256, string.Empty),
            ActionUserId = actionUserId?.Truncate(256, string.Empty),
            SourceApplication = _sourceApplication?.Truncate(256, string.Empty),
            IsActionIdPreferred = IsActionPreferred(actionUserId),
            ActionData = data,
            AuditDate = DateTime.UtcNow
        };

        await _context.AuditEntries.AddAsync(entry);
    }

    /// <summary>
    /// Reads the identifier the repository/manager layer stamped onto the entity for this action
    /// (<c>CreatedById</c>, <c>LastModifiedById</c>, <c>DeletedById</c> or <c>RestoredById</c>).
    /// Returns <c>null</c> for non-auditable entities and for actions with no stamped field (hard delete).
    /// </summary>
    private static string? ResolveActionUserId(object entity, AuditAction action)
    {
        return action switch
        {
            AuditAction.Create => (entity as BaseCreateModel)?.CreatedById,
            AuditAction.Update => (entity as AuditModel)?.LastModifiedById,
            AuditAction.SoftDelete => (entity as AuditModel)?.DeletedById,
            AuditAction.Restore => (entity as AuditModel)?.RestoredById,
            _ => null
        };
    }

    /// <summary>
    /// Determines whether <paramref name="actionUserId"/> is a usable actor that should be preferred
    /// over the context-level <see cref="_userId"/> — i.e. it is populated, is not the
    /// <see cref="IUserInfo.MissingUserInfoId"/> sentinel, and differs from the context user.
    /// </summary>
    private bool IsActionPreferred(string? actionUserId)
        => !string.IsNullOrWhiteSpace(actionUserId)
           && actionUserId != IUserInfo.MissingUserInfoId
           && !string.Equals(actionUserId, _userId, StringComparison.Ordinal);

    private static AuditAction? ResolveAction(EntityEntry entry)
    {
        return entry.State switch
        {
            EntityState.Added => AuditAction.Create,
            EntityState.Deleted => AuditAction.Delete,
            EntityState.Modified => ResolveModifiedAction(entry),
            _ => null
        };
    }

    private static AuditAction ResolveModifiedAction(EntityEntry entry)
    {
        var isDeletedProp = entry.Properties
            .FirstOrDefault(p => p.Metadata.Name == nameof(AuditModel.IsDeleted));

        if (isDeletedProp is { IsModified: true })
        {
            var wasDeleted = isDeletedProp.OriginalValue is true;
            var isNowDeleted = isDeletedProp.CurrentValue is true;

            if (!wasDeleted && isNowDeleted)
                return AuditAction.SoftDelete;

            if (wasDeleted && !isNowDeleted)
                return AuditAction.Restore;
        }

        return AuditAction.Update;
    }

    /// <summary>
    /// Serialises the entity's primary (or composite) key as a JSON object keyed by property name.
    /// Key properties are ordered by the key definition so the output is stable across saves.
    /// Returns <c>null</c> for keyless entities or if serialisation fails.
    /// </summary>
    private static string? SerializeKey(EntityEntry entry)
    {
        try
        {
            var key = entry.Metadata.FindPrimaryKey();
            if (key is null)
                return null;

            var keyValues = new Dictionary<string, object?>();
            foreach (var prop in key.Properties)
                keyValues[prop.Name] = entry.Property(prop.Name).CurrentValue;

            return keyValues.Count > 0 ? JsonSerializer.Serialize(keyValues) : null;
        }
        catch
        {
            return null;
        }
    }

    private string? SerializeChanges(EntityEntry entry, AuditAction action)
    {
        try
        {
            if (action == AuditAction.Create)
            {
                var created = entry.Properties
                    .Where(p => p.CurrentValue is not null)
                    .ToDictionary(p => p.Metadata.Name, p => AuditValue(p, p.CurrentValue));
                return created.Count > 0 ? JsonSerializer.Serialize(created) : null;
            }

            var changes = entry.Properties
                .Where(p => p.IsModified)
                .ToDictionary(p => p.Metadata.Name, p => new
                {
                    From = AuditValue(p, p.OriginalValue),
                    To = AuditValue(p, p.CurrentValue)
                });
            return changes.Count > 0 ? JsonSerializer.Serialize(changes) : null;
        }
        catch
        {
            return null;
        }
    }

    // A null stays null, so the trail still shows a secret being set or cleared.
    private object? AuditValue(PropertyEntry property, object? value)
        => value is not null && IsRedacted(property) ? RedactedValue : value;

    private bool IsRedacted(PropertyEntry property)
    {
        var member = property.Metadata.PropertyInfo;
        if (member is not null && Attribute.IsDefined(member, typeof(AuditRedactAttribute)))
            return true;

        var entityType = property.EntityEntry.Metadata.ClrType;
        return _redacted.Any(r => r.Property == property.Metadata.Name && r.EntityType.IsAssignableFrom(entityType));
    }
}
