using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data;

/// <summary>How a battery's table says what its rows become when its key turns from a store-numbered integer into a Guid.</summary>
internal static class StoreKeyRebuildBuilderExtensions
{
    /// <summary>
    ///     Marks the table for a key rebuild: the migration that turns its integer key into a Guid carries the rows over
    ///     under ids made from <paramref name="keepBy" /> — the waiting ones always, without their
    ///     <paramref name="released" /> claim; the processed ones only when <paramref name="history" />. With no
    ///     <paramref name="keepBy" /> nothing is carried, and the migration refuses while a row has no <paramref name="pending" />.
    /// </summary>
    /// <param name="builder">The table's entity.</param>
    /// <param name="pending">The property that is null on a row still to be processed, or null when no row ever waits.</param>
    /// <param name="keepBy">The instant a carried row's new id is made from, or null when no row is carried.</param>
    /// <param name="history">Whether the processed rows are carried too, or dropped.</param>
    /// <param name="released">The properties a waiting row is carried without: the claim an instance held on it.</param>
    internal static EntityTypeBuilder RebuildsStoreKey(
        this EntityTypeBuilder builder, string? pending, string? keepBy, bool history = true, params string[] released)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.HasAnnotation(StoreKeyRebuild.Annotation, StoreKeyRebuild.Format(pending, keepBy, history && keepBy is not null, released));
    }
}
