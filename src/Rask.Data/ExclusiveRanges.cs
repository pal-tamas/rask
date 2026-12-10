using System.ComponentModel;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data;

/// <summary>
///     The rule of each exclusive range — a range value object saying <c>IExclusive&lt;…&gt;</c>: no two rows that share what its type arguments name may share a moment of it.
///     The generated model declares it; the model resolves it to columns once every relationship is in place, and each
///     provider holds it (PostgreSQL's exclusion constraint, SQL Server's and SQLite's triggers). Called by generated code.
/// </summary>
/// <remarks>
///     A <c>Range</c> is half-open, <c>[start, end)</c>, a <c>DateRange</c> whole days, <c>[from, to]</c>; a null end is open,
///     and an empty range conflicts with nothing. A save that breaks it is refused under the range's field: by a check
///     before it with the catalog's <c>ValidationOverlapsWith</c>, naming the row, by the database with <c>ValidationOverlaps</c>.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class ExclusiveRanges
{
    /// <summary>Declares the rule of <paramref name="range" />.</summary>
    /// <param name="entity">The entity's builder.</param>
    /// <param name="range">The range's property: a <c>Range</c> value object of its own two columns.</param>
    /// <param name="tenant">Whether the tenant is part of the key.</param>
    /// <param name="by">The aggregates the row names whose keys are part of it: a child's parent, a reference.</param>
    /// <param name="values">The row's own properties that are part of it: each holds a value a type argument names.</param>
    /// <param name="rows">The rows the rule holds, or null for every row.</param>
    /// <param name="condition">What declares <paramref name="rows" />, for an error: <c>HeldPeriod.When</c>.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static EntityTypeBuilder Declare(
        EntityTypeBuilder entity, string range, bool tenant, Type[] by, string[] values, LambdaExpression? rows, string? condition)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentException.ThrowIfNullOrEmpty(range);
        ArgumentNullException.ThrowIfNull(by);
        ArgumentNullException.ThrowIfNull(values);

        var declared = entity.Metadata.FindAnnotation(NoOverlapDeclaration.Annotation)?.Value as List<NoOverlapDeclaration> ?? [];
        declared.RemoveAll(d => string.Equals(d.Range, range, StringComparison.Ordinal));
        declared.Add(new NoOverlapDeclaration(values, range, ModelSentences.OverlapsMessage)
        {
            By = by,
            Tenant = tenant,
            Rows = NoOverlapDeclaration.RowsOf(rows, condition),
        });
        entity.Metadata.SetAnnotation(NoOverlapDeclaration.Annotation, declared);
        return entity;
    }
}
