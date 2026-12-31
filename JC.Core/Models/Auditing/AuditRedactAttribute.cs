namespace JC.Core.Models.Auditing;

/// <summary>
/// Keeps a property's value out of the audit trail. A change is still recorded, with the value shown as
/// <c>[redacted]</c>. For a class you cannot edit, use <c>CoreAuditOptions.Redact</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class AuditRedactAttribute : Attribute;
