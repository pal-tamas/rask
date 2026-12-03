using System.Diagnostics.CodeAnalysis;

namespace Rask.Data;

/// <summary>
///     A shared aggregate's <see cref="BelongsToTenant{TAggregate}" /> references on its read face: the tenant in flight's
///     sharing row, which the face loads with itself and reads each value and navigation off.
/// </summary>
/// <param name="rowType">The generated type of the sharing row as the face reads it — <c>ProductReadTenantValues</c>.</param>
/// <param name="navigation">The face's collection of it, holding the tenant in flight's row or none — <c>__TenantValues</c>.</param>
/// <param name="references">Each value's navigation from the row to the read face of the row it names.</param>
public sealed class ReadTenantValuesMapping(
    [DynamicallyAccessedMembers(DataTrimming.Entity)] Type rowType,
    string navigation,
    IReadOnlyList<ReadReferenceMapping> references)
{
    /// <summary>The generated type of the sharing row as the face reads it.</summary>
    [DynamicallyAccessedMembers(DataTrimming.Entity)]
    public Type RowType { get; } = rowType;

    /// <summary>The face's collection of it.</summary>
    public string Navigation { get; } = navigation;

    /// <summary>Each value's navigation to the row it names: <c>Category</c>, by <c>CategoryId</c>.</summary>
    public IReadOnlyList<ReadReferenceMapping> References { get; } = references;
}
