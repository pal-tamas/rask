using System.Diagnostics.CodeAnalysis;
using Rask.Core.Forms;
using Rask.Wire;

namespace Rask;

/// <summary>What an aggregate's generated <c>Editor(…)</c> hands its editor. Not an API to write against.</summary>
/// <typeparam name="TAggregate">The aggregate edited.</typeparam>
/// <typeparam name="TId">Its id.</typeparam>
/// <typeparam name="TInput">The model its create and update share, or <see cref="object" /> when they share none.</typeparam>
/// <param name="name">The aggregate's name, as the heading says it: its <c>[DisplayName]</c>, else its type name in words.</param>
/// <param name="id">Reads the address's id, throwing the aggregate's <c>NotFound</c> for one it cannot read.</param>
/// <param name="missing">What an id no row has throws: the aggregate's <c>NotFound</c>.</param>
/// <param name="stored">Reads the aggregate as it is stored now, for a save whose entry hands it not back.</param>
/// <param name="create">The form of the generated create over the shared model, or null.</param>
/// <param name="update">The form of the generated update over the shared model, or null.</param>
/// <param name="check">What deleting the record would be refused for, or null for an aggregate that cannot be deleted.</param>
/// <param name="delete">Deletes the record, or null for an aggregate that cannot be deleted.</param>
/// <param name="mayDelete">Whether the signed-in principal may delete it.</param>
/// <param name="saved">What runs once a form has saved, handed the saved aggregate.</param>
/// <param name="deleted">What runs once the record is deleted.</param>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed class UiAggregateEditorWiring<TAggregate, TId,
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TInput>(
    string name,
    Func<string, TId> id,
    Func<TId, Exception> missing,
    Func<TId, CancellationToken, Task<TAggregate>> stored,
    Func<OperationForm<TInput>>? create,
    Func<TId, OperationForm<TInput>>? update,
    Func<TId, CancellationToken, Task<IReadOnlyList<FieldFailure>>>? check,
    Func<TId, CancellationToken, Task>? delete,
    Func<bool> mayDelete,
    Action<TAggregate>? saved,
    Action? deleted)
    where TAggregate : class
    where TId : notnull
    where TInput : class
{
    internal string Name { get; } = name;

    internal Func<string, TId> Id { get; } = id;

    internal Func<TId, Exception> Missing { get; } = missing;

    internal Func<TId, CancellationToken, Task<TAggregate>> Stored { get; } = stored;

    internal Func<OperationForm<TInput>>? Create { get; } = create;

    internal Func<TId, OperationForm<TInput>>? Update { get; } = update;

    internal Func<TId, CancellationToken, Task<IReadOnlyList<FieldFailure>>>? Check { get; } = check;

    internal Func<TId, CancellationToken, Task>? Delete { get; } = delete;

    internal Func<bool> MayDelete { get; } = mayDelete;

    internal Action<TAggregate>? Saved { get; } = saved;

    internal Action? Deleted { get; } = deleted;
}
