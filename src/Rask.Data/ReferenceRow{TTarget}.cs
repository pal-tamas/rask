using System.ComponentModel;

namespace Rask.Data;

/// <summary>
///     One row of a <see cref="ReferencesMany{TTarget}" />'s table: the owner's id and one target's id, nothing more. Rask's
///     generated code declares one per set, which the set writes and EF Core loads; an app never names it.
/// </summary>
/// <typeparam name="TTarget">The aggregate the set refers to.</typeparam>
[EditorBrowsable(EditorBrowsableState.Never)]
#pragma warning disable S2326 // TTarget types the row for EF Core and the generated navigation: one row base per target, never read here
public abstract class ReferenceRow<TTarget> : IEntity
#pragma warning restore S2326
    where TTarget : class, IEntity
{
    /// <summary>The owner's id, as EF Core writes it back from the owner.</summary>
    internal object? Owner { get; set; }

    /// <summary>The target's id: what the set holds.</summary>
    internal object? Target { get; set; }

    // The two columns, by their names — ReportId, CardId — as EF Core reads and writes them: indexer properties
    // (ReferencesManyRelationships), so the row holds nothing but the two ids.
    private protected object? this[string column]
    {
        get => IsTarget(column) ? Target : Owner;
        set
        {
            if (IsTarget(column))
            {
                Target = value;
            }
            else
            {
                Owner = value;
            }
        }
    }

    private bool IsTarget(string column)
    {
        var declaration = ReferencesManyRows.Of(GetType());
        if (string.Equals(column, declaration.TargetProperty, StringComparison.Ordinal))
        {
            return true;
        }

        if (!string.Equals(column, declaration.OwnerProperty, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"A row of '{declaration.Owner.Name}.{declaration.Property}' holds '{declaration.OwnerProperty}' and '{declaration.TargetProperty}', and no '{column}'.");
        }

        return false;
    }
}
