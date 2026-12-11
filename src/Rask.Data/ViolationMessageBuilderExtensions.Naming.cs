using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data;

public static partial class ViolationMessageBuilderExtensions
{
    /// <summary>
    ///     Makes the index unique, and says what a save that violates it fails with — naming the row the value collided
    ///     with, read as its read face once the database has refused the save.
    /// </summary>
    /// <typeparam name="TEntity">The entity the index is on.</typeparam>
    /// <typeparam name="TRead">Its read face: <c>DriverRead</c> for <c>Driver</c>.</typeparam>
    /// <param name="index">The index.</param>
    /// <param name="message">The sentence about the row that holds the value already: <c>taken =&gt; $"The card is {taken.Name}'s."</c></param>
    /// <returns>The same builder.</returns>
    /// <remarks>
    ///     <code>
    /// b.HasIndex(d =&gt; d.Card).IsUnique(taken =&gt; $"The card is already {taken.Name}'s.");
    ///     </code>
    ///     <para>
    ///         The read face generates the overload that call binds to, so the lambda's parameter is typed by itself; this one
    ///         takes an explicitly typed lambda, <c>(DriverRead taken) =&gt; …</c>.
    ///     </para>
    ///     <para>
    ///         The database still decides: nothing is read before the save. Only a violation pays for ONE read of the row by
    ///         the index's values, through the tenant in flight. When that row is not the reader's to see — another tenant's,
    ///         on an index that holds across tenants — or the read finds nothing, the failure says the strings catalog's
    ///         neutral <c>ValidationTaken</c> instead. A form's dry run and its field checks name the row the same way.
    ///     </para>
    /// </remarks>
    public static IndexBuilder<TEntity> IsUnique<TEntity, [DynamicallyAccessedMembers(DataTrimming.Entity)] TRead>(
        this IndexBuilder<TEntity> index, Func<TRead, string> message)
        where TRead : class, IReadModel
    {
        ArgumentNullException.ThrowIfNull(index);
        ArgumentNullException.ThrowIfNull(message);

        index.Metadata.SetAnnotation(UniqueViolation.Annotation, UniqueNaming.Message);
        index.IsUnique();
        UniqueNaming.Remember(index.Metadata, new UniqueNamer<TRead>(message));
        return index;
    }
}
