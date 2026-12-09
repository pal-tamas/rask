namespace Rask.Data;

/// <summary>
///     What one <c>b.NoOverlap(…)</c> said, by property name, until the model is finalized and
///     <see cref="NoOverlapConvention" /> resolves it to columns (<see cref="NoOverlapRule" />).
/// </summary>
/// <param name="Keys">The properties two rows must share to conflict.</param>
/// <param name="Range">The <c>Range</c> value object holding both ends, or null when <paramref name="From" /> and <paramref name="To" /> name them.</param>
/// <param name="From">The property of the inclusive start, or null for a <paramref name="Range" />.</param>
/// <param name="To">The property of the exclusive end — null in a row is open — or null for a <paramref name="Range" />.</param>
/// <param name="Message">What a refused row is told, under the range's field.</param>
internal sealed record NoOverlapDeclaration(IReadOnlyList<string> Keys, string? Range, string? From, string? To, string Message)
{
    /// <summary>The entity-type annotation the declarations are kept under while the model is built.</summary>
    internal const string Annotation = "Rask:NoOverlap:Declared";

    /// <summary>The properties two rows must share to conflict, by name.</summary>
    public IReadOnlyList<string> Keys { get; private set; } = Keys;

    /// <summary>The rows the rule holds, or null for every row.</summary>
    internal DeclaredExpression? Rows { get; set; }

    /// <summary>What names the row a refused one overlaps — <c>held =&gt; …</c> — or null for <see cref="Message" /> as it is.</summary>
    internal IUniqueNamer? Namer { get; init; }

    /// <summary>Puts the tenant first in the key, once: the root's tenant, which every row of its aggregate keeps.</summary>
    internal void WithinRootTenant()
    {
        if (!Keys.Contains(Columns.TenantId, StringComparer.Ordinal))
        {
            Keys = [Columns.TenantId, .. Keys];
        }
    }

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
}
