using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.ValueGeneration;

namespace Rask.Data;

/// <summary>A new row's id, of whatever type its table keeps: what an entity keyed by that type gives itself (<see cref="NewKeys" />).</summary>
internal sealed class RowIdGenerator : ValueGenerator
{
    /// <inheritdoc />
    public override bool GeneratesTemporaryValues => false;

    /// <inheritdoc />
    protected override object NextValue(EntityEntry entry) => NewKeys.Make(entry.Metadata.FindProperty(BelongsToLinks.RowId)!.ClrType);
}
