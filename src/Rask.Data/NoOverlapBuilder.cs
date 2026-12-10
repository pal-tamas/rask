using System.Linq.Expressions;

namespace Rask.Data;

/// <summary>
///     A rule <see cref="NoOverlapBuilderExtensions" /> declared, still open to say which rows it holds:
///     <c>b.NoOverlap(x =&gt; x.Code, x =&gt; x.Period, "…").Where(x =&gt; x.DriverId != null)</c>.
/// </summary>
/// <typeparam name="TEntity">The entity the rule is declared on.</typeparam>
public sealed class NoOverlapBuilder<TEntity>
    where TEntity : class
{
    private readonly NoOverlapDeclaration _declaration;

    internal NoOverlapBuilder(NoOverlapDeclaration declaration) => _declaration = declaration;

    /// <summary>
    ///     Holds the rule over the rows <paramref name="rows" /> keeps only: another row it leaves out never conflicts, and
    ///     a row it leaves out is never refused.
    /// </summary>
    /// <param name="rows">
    ///     The rows the rule holds, in the subset a filtered index takes — the entity's columns compared with constants,
    ///     joined by <c>&amp;&amp;</c>: <c>x =&gt; x.DriverId != null</c>.
    /// </param>
    /// <returns>The same rule.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="rows" /> is null.</exception>
    public NoOverlapBuilder<TEntity> Where(Expression<Func<TEntity, bool>> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        _declaration.Rows = new DeclaredExpression(rows, $"NoOverlap(…).Where({rows})");
        return this;
    }

    /// <summary>
    ///     Holds the rule within one tenant: rows of two tenants never conflict. The tenant is the aggregate root's — on a
    ///     child, which says no tenant of its own, the copy of it Rask keeps on every row of the aggregate.
    /// </summary>
    /// <returns>The same rule.</returns>
    /// <remarks>
    ///     <code>
    /// b.NoOverlap(chip =&gt; chip.Code, chip =&gt; chip.Period, held =&gt; ChipTexts.CodeHeldBy(held)).WithinRootTenant();
    ///     </code>
    ///     The same as naming <c>TenantId</c> first in the key, which a child has no member for. A row whose tenant is
    ///     still empty — one an older release wrote, before its aggregate saved it again — conflicts with nothing.
    ///     The entity has to belong to a tenant: an aggregate that says <c>IBelongsTo&lt;TTenant&gt;</c>, or a child of one;
    ///     any other is refused when the model is built.
    /// </remarks>
    public NoOverlapBuilder<TEntity> WithinRootTenant()
    {
        _declaration.WithinRootTenant();
        return this;
    }

    /// <summary>
    ///     Says the rule holds across every tenant on purpose, and why: its key leaves the tenant out, so one tenant's row
    ///     conflicts with another's.
    /// </summary>
    /// <param name="reason">Why the rule spans every tenant, in a few words — required, so the crossing says what it is for.</param>
    /// <returns>The same rule.</returns>
    /// <remarks>
    ///     A declaration and nothing else — the rule is exactly what it was — read by RASK197, which reports a rule on a
    ///     tenant's aggregate whose key leaves the tenant out. A unique value says it by naming no tenant:
    ///     a value object saying <c>IUnique</c>.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="reason" /> is null, empty or white space.</exception>
    public NoOverlapBuilder<TEntity> AcrossTenants(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        return this;
    }
}
