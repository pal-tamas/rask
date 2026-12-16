using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>The table of a <see cref="ReferencesMany{TTarget}" />, as its owner's <c>Configure</c> names it.</summary>
public sealed class ReferencesManyBuilder
{
    private readonly ReferencesManyDeclaration _declaration;

    internal ReferencesManyBuilder(ReferencesManyDeclaration declaration, IMutableEntityType row)
    {
        _declaration = declaration;
        Metadata = row;
    }

    /// <summary>The set's row, as EF Core maps it.</summary>
    public IMutableEntityType Metadata { get; }

    /// <summary>
    ///     Names the set's table — and its columns, when they are not <c>{Owner}Id</c> and <c>{Target}Id</c>:
    ///     <c>.ToTable("ForeignTaxProductCategoryCountries", ownerColumn: "ForeignTaxProductCategoryId")</c>.
    /// </summary>
    /// <param name="name">The table.</param>
    /// <param name="ownerColumn">The owner's column, or null for <c>{Owner}Id</c>.</param>
    /// <param name="targetColumn">The target's column, or null for <c>{Target}Id</c>.</param>
    /// <returns>The same builder.</returns>
    public ReferencesManyBuilder ToTable(string name, string? ownerColumn = null, string? targetColumn = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        Metadata.SetTableName(name);
        if (ownerColumn is not null)
        {
            Metadata.FindProperty(_declaration.OwnerProperty)!.SetColumnName(ownerColumn);
        }

        if (targetColumn is not null)
        {
            Metadata.FindProperty(_declaration.TargetProperty)!.SetColumnName(targetColumn);
        }

        return this;
    }
}
