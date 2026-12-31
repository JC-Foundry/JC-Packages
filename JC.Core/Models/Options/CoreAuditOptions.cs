namespace JC.Core.Models.Options;

/// <summary>
/// Options controlling audit trail behaviour.
/// </summary>
public class CoreAuditOptions
{
    /// <summary>
    /// The name of this application, stamped onto <c>AuditEntry.SourceApplication</c> so that records
    /// can be attributed to the application that wrote them (useful when several applications share a
    /// database). <c>null</c> by default — leave unset if attribution is not required.
    /// </summary>
    public string? ApplicationName { get; set; }

    internal List<(Type EntityType, string Property)> RedactedProperties { get; } = [];

    /// <summary>
    /// Keeps the values of these properties out of the audit trail, for an entity class you cannot edit.
    /// Also applies to classes derived from <typeparamref name="TEntity"/>.
    /// On your own classes, use <see cref="Auditing.AuditRedactAttribute"/>.
    /// </summary>
    /// <typeparam name="TEntity">The entity class.</typeparam>
    /// <param name="propertyNames">The property names, best given with <c>nameof</c>.</param>
    /// <returns>The same options, so calls can be chained.</returns>
    /// <exception cref="ArgumentException">Thrown if the class has no property with a given name.</exception>
    public CoreAuditOptions Redact<TEntity>(params string[] propertyNames)
        where TEntity : class
    {
        foreach (var name in propertyNames)
        {
            // A misspelt name would otherwise leave the value in the audit trail unnoticed.
            if (typeof(TEntity).GetProperties().All(p => p.Name != name))
                throw new ArgumentException($"'{typeof(TEntity).Name}' has no property named '{name}'.", nameof(propertyNames));

            RedactedProperties.Add((typeof(TEntity), name));
        }

        return this;
    }
}
