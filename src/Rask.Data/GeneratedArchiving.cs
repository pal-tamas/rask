using System.ComponentModel;
using Rask.Core.Authorization;
using Rask.Values;

namespace Rask.Data;

/// <summary>
///     The step behind the generated <c>X.Archive(id, version)</c> and <c>X.Restore(id, version)</c> of an aggregate that
///     says <see cref="IArchivable" />, run by <see cref="GeneratedOperations" /> as any operation is: its rule asked, the
///     aggregate loaded at the version read, the step, the save. Written by generated code only.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class GeneratedArchiving
{
    /// <summary>Archives <paramref name="aggregate" /> as of <see cref="Clock.Now" />.</summary>
    /// <param name="aggregate">The aggregate, loaded.</param>
    /// <returns>A completed task: the save that follows writes it.</returns>
    /// <exception cref="Archived">It is archived already.</exception>
    public static Task Archive(object aggregate)
    {
        var stamp = Stamp(aggregate);
        if (stamp.ArchivedAt is not null)
        {
            throw ArchivedWrite.Refusal();
        }

        stamp.ArchivedAt = Timestamp.Now;
        return Task.CompletedTask;
    }

    /// <summary>Brings <paramref name="aggregate" /> back into use, as it was before it was archived.</summary>
    /// <param name="aggregate">The aggregate, loaded.</param>
    /// <returns>A completed task: the save that follows writes it.</returns>
    public static Task Restore(object aggregate)
    {
        Stamp(aggregate).ArchivedAt = null;
        return Task.CompletedTask;
    }

    /// <summary>
    ///     Whether the signed-in user meets the roles of <paramref name="aggregate" />'s <c>Archive</c> — what a list row's
    ///     menu shows its archive and restore by; the entry asks the whole rule when it runs.
    /// </summary>
    /// <param name="aggregate">The aggregate.</param>
    /// <returns>True when the roles admit the user.</returns>
    public static bool Admits(Type aggregate)
    {
        ArgumentNullException.ThrowIfNull(aggregate);
        return AccessRule.AdmitsNow(Current.Principal, OperationRules.TryGet(aggregate, "Archive", out var rule) ? rule : []);
    }

    private static IArchivedStamp Stamp(object aggregate)
    {
        ArgumentNullException.ThrowIfNull(aggregate);
        return aggregate as IArchivedStamp
               ?? throw new InvalidOperationException($"{aggregate.GetType().Name} derives no Entity<TId>, so it has no ArchivedAt.");
    }
}
