using Microsoft.EntityFrameworkCore;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     One <c>HasMany&lt;T&gt;</c> of another aggregate, as generated code declared it: the parent holding it, the dependent
///     aggregate whose <c>BelongsTo</c> names the parent, and the three things a delete of the parent does with them.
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
    ///     What the delete of the dependents of the parent with <paramref name="key" /> would be refused for — the first refused
    ///     dependent's rules, or those of one of its own dependents; empty when every one may go. With
    ///     <paramref name="demandRoles" />, a principal the roles of a dependent's <c>Delete</c> refuse is refused too.
    /// </summary>
    Task<IReadOnlyList<FieldFailure>> Refusals(object key, bool demandRoles, CancellationToken cancellationToken);

    /// <summary>Deletes the dependents of the parent with <paramref name="key" />, a batch to a transaction.</summary>
    Task Delete(object key, CancellationToken cancellationToken);

    /// <summary>Stages the delete of the dependents of the parent with <paramref name="key" /> on <paramref name="context" />.</summary>
    Task Stage(DbContext context, object key, CancellationToken cancellationToken);
}
