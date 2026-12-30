using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.ValueGeneration;

namespace Rask.Data;

/// <summary>A new row's id: the uuid an entity gives itself (<see cref="NewKeys" />), as text.</summary>
internal sealed class RowIdGenerator : ValueGenerator
{
    /// <inheritdoc />
    public override bool GeneratesTemporaryValues => false;

    /// <inheritdoc />
    protected override object NextValue(EntityEntry entry) => Uuid.Create().ToString("D");
}
