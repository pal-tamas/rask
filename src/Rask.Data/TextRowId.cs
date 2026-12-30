using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.ValueGeneration;

namespace Rask.Data;

/// <summary>A new row's id, as the text a column of an app's own holds it in.</summary>
internal sealed class TextRowId : ValueGenerator<string>
{
    /// <inheritdoc />
    public override bool GeneratesTemporaryValues => false;

    /// <inheritdoc />
    public override string Next(EntityEntry entry) => Uuid.Create().ToString();
}
