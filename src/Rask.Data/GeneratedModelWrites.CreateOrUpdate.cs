using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;

namespace Rask.Data;

// The persistence half of a generated `Supply.CreateOrUpdate(source, externalId, create, update)` — one overload for each
// shape of the factory (built, or awaited) and of the change (a step, or one that awaits reads of its own) — and of a
// generated `Obu.FindOrCreate(number, create)`.
public static partial class GeneratedModelWrites
{
    /// <summary>
    ///     Finds the aggregate <paramref name="key" /> matches — a unique index's columns, the tenant aside — and runs
    ///     <paramref name="update" /> on it, or saves the one <paramref name="create" /> builds when none does.
    /// </summary>
    /// <param name="key">The unique index's columns, each equal to its value.</param>
    /// <param name="create">Builds the new one, through the aggregate's factory.</param>
    /// <param name="update">Changes the stored one, through the aggregate's own method.</param>
    /// <param name="cancellationToken">Cancels the read and the save; unset, the work this call belongs to does.</param>
    /// <returns>The aggregate as saved, and whether it was created.</returns>
    public static Task<(TEntity Row, bool Created)> CreateOrUpdate<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        Expression<Func<TEntity, bool>> key,
        Func<TEntity> create,
        Action<TEntity> update,
        CancellationToken cancellationToken = default)
        where TEntity : class, IAggregate
    {
        ArgumentNullException.ThrowIfNull(create);
        ArgumentNullException.ThrowIfNull(update);
        return BulkCreateOrUpdate.Run(key, () => Task.FromResult(create()), Step(update), cancellationToken);
    }

    /// <summary>
    ///     Finds the aggregate <paramref name="key" /> matches and runs <paramref name="update" /> on it, or saves the one
    ///     <paramref name="create" /> builds — through an asynchronous factory.
    /// </summary>
    /// <param name="key">The unique index's columns, each equal to its value.</param>
    /// <param name="create">Builds the new one, through the aggregate's factory.</param>
    /// <param name="update">Changes the stored one, through the aggregate's own method.</param>
    /// <param name="cancellationToken">Cancels the read and the save; unset, the work this call belongs to does.</param>
    /// <returns>The aggregate as saved, and whether it was created.</returns>
    public static Task<(TEntity Row, bool Created)> CreateOrUpdate<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        Expression<Func<TEntity, bool>> key,
        Func<Task<TEntity>> create,
        Action<TEntity> update,
        CancellationToken cancellationToken = default)
        where TEntity : class, IAggregate
    {
        ArgumentNullException.ThrowIfNull(update);
        return BulkCreateOrUpdate.Run(key, create, Step(update), cancellationToken);
    }

    /// <summary>
    ///     Finds the aggregate <paramref name="key" /> matches and awaits <paramref name="update" /> on it, or saves the one
    ///     <paramref name="create" /> builds.
    /// </summary>
    /// <param name="key">The unique index's columns, each equal to its value.</param>
    /// <param name="create">Builds the new one, through the aggregate's factory.</param>
    /// <param name="update">Changes the stored one, through the aggregate's own method; it may await reads of its own.</param>
    /// <param name="cancellationToken">Cancels the read and the save; unset, the work this call belongs to does.</param>
    /// <returns>The aggregate as saved, and whether it was created.</returns>
    public static Task<(TEntity Row, bool Created)> CreateOrUpdate<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        Expression<Func<TEntity, bool>> key,
        Func<TEntity> create,
        Func<TEntity, Task> update,
        CancellationToken cancellationToken = default)
        where TEntity : class, IAggregate
    {
        ArgumentNullException.ThrowIfNull(create);
        return BulkCreateOrUpdate.Run(key, () => Task.FromResult(create()), update, cancellationToken);
    }

    /// <summary>
    ///     Finds the aggregate <paramref name="key" /> matches and awaits <paramref name="update" /> on it, or saves the one
    ///     <paramref name="create" /> builds — through an asynchronous factory.
    /// </summary>
    /// <param name="key">The unique index's columns, each equal to its value.</param>
    /// <param name="create">Builds the new one, through the aggregate's factory.</param>
    /// <param name="update">Changes the stored one, through the aggregate's own method; it may await reads of its own.</param>
    /// <param name="cancellationToken">Cancels the read and the save; unset, the work this call belongs to does.</param>
    /// <returns>The aggregate as saved, and whether it was created.</returns>
    public static Task<(TEntity Row, bool Created)> CreateOrUpdate<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        Expression<Func<TEntity, bool>> key,
        Func<Task<TEntity>> create,
        Func<TEntity, Task> update,
        CancellationToken cancellationToken = default)
        where TEntity : class, IAggregate =>
        BulkCreateOrUpdate.Run(key, create, update, cancellationToken);

    /// <summary>
    ///     The aggregate <paramref name="key" /> matches, as it is stored — or, when none does, the one
    ///     <paramref name="create" /> builds, saved: the generated <c>X.FindOrCreate(key…, create)</c>.
    /// </summary>
    /// <param name="key">The unique index's columns, each equal to its value.</param>
    /// <param name="create">Builds the new one, through the aggregate's factory.</param>
    /// <param name="cancellationToken">Cancels the read and the save; unset, the work this call belongs to does.</param>
    /// <returns>The aggregate found or saved, and whether it was created.</returns>
    public static Task<(TEntity Row, bool Created)> FindOrCreate<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        Expression<Func<TEntity, bool>> key,
        Func<TEntity> create,
        CancellationToken cancellationToken = default)
        where TEntity : class, IAggregate
    {
        ArgumentNullException.ThrowIfNull(create);
        return BulkCreateOrUpdate.Run(key, () => Task.FromResult(create()), update: null, cancellationToken);
    }

    /// <summary>
    ///     The aggregate <paramref name="key" /> matches, as it is stored — or the one <paramref name="create" /> builds,
    ///     saved — through an asynchronous factory.
    /// </summary>
    /// <param name="key">The unique index's columns, each equal to its value.</param>
    /// <param name="create">Builds the new one, through the aggregate's factory.</param>
    /// <param name="cancellationToken">Cancels the read and the save; unset, the work this call belongs to does.</param>
    /// <returns>The aggregate found or saved, and whether it was created.</returns>
    public static Task<(TEntity Row, bool Created)> FindOrCreate<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        Expression<Func<TEntity, bool>> key,
        Func<Task<TEntity>> create,
        CancellationToken cancellationToken = default)
        where TEntity : class, IAggregate =>
        BulkCreateOrUpdate.Run(key, create, update: null, cancellationToken);

    private static Func<TEntity, Task> Step<TEntity>(Action<TEntity> update) => entity =>
    {
        update(entity);
        return Task.CompletedTask;
    };
}
