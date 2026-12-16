using System.Diagnostics.CodeAnalysis;

namespace Rask.Data;

/// <summary>
///     One <see cref="ReferencesMany{TTarget}" /> as its generated code declared it: the owner, the property, the target,
///     the row type Rask generated for it, the two key types and the hidden navigation EF Core maps the rows through.
/// </summary>
internal sealed record ReferencesManyDeclaration(
    [property: DynamicallyAccessedMembers(DataTrimming.Entity)] Type Owner,
    string Property,
    [property: DynamicallyAccessedMembers(DataTrimming.Entity)] Type Target,
    [property: DynamicallyAccessedMembers(DataTrimming.Entity)] Type Row,
    [property: DynamicallyAccessedMembers(DataTrimming.Entity)] Type OwnerKey,
    [property: DynamicallyAccessedMembers(DataTrimming.Entity)] Type TargetKey,
    string Navigation,
    Func<object, IEnumerable<object>> Read)
{
    /// <summary>The owner's column, by default: <c>ReportId</c>.</summary>
    public string OwnerProperty => Owner.Name + ReferencesDeclaration.KeySuffix;

    /// <summary>The target's column, by default: <c>CardId</c>.</summary>
    public string TargetProperty => Target.Name + ReferencesDeclaration.KeySuffix;

    /// <summary>The table, by default: <c>ReportCards</c>.</summary>
    public string Table => Owner.Name + Property;
}
