using Microsoft.EntityFrameworkCore;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     One <c>HasMany&lt;T&gt;</c> of another aggregate, as generated code declared it: the parent holding it, the dependent
///     aggregate whose <c>BelongsTo</c> names the parent, and what a delete of the parent asks of them.
/// </summary>
internal interface IDependents
{
    /// <summary>The aggregate that declares the <c>HasMany</c>.</summary>
    Type Parent { get; }

    /// <summary>The dependent aggregate.</summary>
    Type Dependent { get; }

    /// <summary>The property's name: <c>Transactions</c>.</summary>
    string Property { get; }

    /// <summary>Whether <paramref name="column" /> of <paramref name="entity" /> is the reference these dependents name the parent by.</summary>
    bool IsBack(Type entity, string column);

    /// <summary>Points <paramref name="owner" />'s <c>HasMany</c> at the rows that name it.</summary>
    void Bind(object owner);

    /// <summary>
    ///     What the delete of the parent with <paramref name="key" /> would be refused for by these dependents — their rules,
    ///     their locks, or those of their own dependents; empty when every one may go with it. With
    ///     <paramref name="demandRoles" />, a principal the roles of their <c>Delete</c> refuse is refused too.
    /// </summary>
    Task<IReadOnlyList<FieldFailure>> Refusals(DbContext context, object key, bool demandRoles, CancellationToken cancellationToken);

    /// <summary>As <see cref="Refusals" />, for the dependents of every parent <paramref name="parents" /> (an <c>IQueryable</c> of them) selects.</summary>
    Task<IReadOnlyList<FieldFailure>> RefusalsUnder(DbContext context, IQueryable parents, bool demandRoles, CancellationToken cancellationToken);
}
