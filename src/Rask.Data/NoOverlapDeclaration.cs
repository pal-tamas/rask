using System.Linq.Expressions;

namespace Rask.Data;

/// <summary>
///     What one exclusive range — a value object saying <c>IExclusive&lt;…&gt;</c>, or an <c>Exclusive&lt;TRange, …&gt;</c>
///     property — declared, by property name, until the model is finalized and <see cref="NoOverlapConvention" /> resolves
///     it to columns (<see cref="NoOverlapRule" />).
/// </summary>
/// <param name="Keys">The properties two rows must share to conflict: the values its type arguments name.</param>
/// <param name="Range">The range's property.</param>
/// <param name="Message">What a refused row is told, under the range's field.</param>
internal sealed record NoOverlapDeclaration(IReadOnlyList<string> Keys, string Range, string Message)
{
    /// <summary>The entity-type annotation the declarations are kept under while the model is built.</summary>
    internal const string Annotation = "Rask:NoOverlap:Declared";

    /// <summary>The properties two rows must share to conflict, by name.</summary>
    public IReadOnlyList<string> Keys { get; private set; } = Keys;

    /// <summary>The aggregates whose key the row names, part of the rule's key: a child's parent, a reference.</summary>
    internal IReadOnlyList<Type> By { get; init; } = [];

    /// <summary>Whether the rule is held within the row's tenant.</summary>
    internal bool Tenant { get; init; }

    /// <summary>The rows the rule holds, or null for every row.</summary>
    internal DeclaredExpression? Rows { get; init; }

    /// <summary>
    ///     Renames a key of every rule <paramref name="entityType" /> declares — a <c>BelongsTo</c> named by its reference,
    ///     <c>Vehicle</c>, is its column, <c>VehicleId</c>.
    /// </summary>
    internal static void Rename(Microsoft.EntityFrameworkCore.Metadata.IMutableEntityType entityType, string from, string to)
    {
        if (entityType.FindAnnotation(Annotation)?.Value is not List<NoOverlapDeclaration> declared)
        {
            return;
        }

        foreach (var declaration in declared.Where(d => d.Keys.Contains(from, StringComparer.Ordinal)))
        {
            declaration.Keys = [.. declaration.Keys.Select(k => string.Equals(k, from, StringComparison.Ordinal) ? to : k)];
        }
    }

    /// <summary>The declaration <paramref name="rows" /> narrows, if any, as a filter's C#.</summary>
    internal static DeclaredExpression? RowsOf(LambdaExpression? rows, string? condition) =>
        rows is null ? null : new DeclaredExpression(rows, condition ?? rows.ToString());
}
