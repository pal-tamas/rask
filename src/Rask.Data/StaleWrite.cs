using System.Data.Common;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data;

/// <summary>
///     The one sentence for "somebody else saved this since you read it": a form opened on version 3 of a row that
///     is at version 4 now, refused as a failure about the whole form rather than as EF Core's
///     <see cref="DbUpdateConcurrencyException" />.
/// </summary>
/// <remarks>
///     Said by <c>Find(id, version)</c> before anything is changed, and by every generated write that saves through
///     a context of its own — <c>Update</c>, <c>Delete</c>, <c>Save()</c> — when the commit finds the version moved. A
///     write STAGED on a caller's context (<c>db:</c>) leaves the caller's own <c>SaveChangesAsync</c> to throw EF's
///     exception, since it is theirs to catch.
/// </remarks>
internal static class StaleWrite
{
    /// <summary>What the refusal says: the strings catalog's English.</summary>
    internal const string Message = "Someone else changed this in the meantime. Reload it and try again.";

    /// <summary>
    ///     The sentence in the reader's language — <c>RaskString.ValidationChangedSince</c> through the strings catalog,
    ///     which the host puts here (Rask.Data's server build does not reference Rask.Core); the English without one.
    /// </summary>
    internal static Func<string> Sentence { get; set; } = static () => Message;

    /// <summary>What the refusal of a row deleted since it was read says: the strings catalog's English.</summary>
    internal const string GoneMessage = "Someone else deleted this in the meantime.";

    /// <summary>
    ///     The gone sentence in the reader's language — <c>RaskString.ValidationDeletedSince</c>, put here by the host as
    ///     <see cref="Sentence" /> is; the English without one.
    /// </summary>
    internal static Func<string> GoneSentence { get; set; } = static () => GoneMessage;

    internal static Stale Refusal(Exception? cause = null) => new(Sentence(), innerException: cause);

    internal static NotFound Gone(Exception? cause = null) => new RowMissing(GoneSentence(), cause);

    /// <summary>
    ///     Saves <paramref name="context" /> as one unit (<see cref="SaveUnit" />), refusing a stale save with the sentence
    ///     instead of EF's exception.
    /// </summary>
    /// <remarks>
    ///     A concurrency failure the database says is worth retrying is not a stale row: Npgsql files PostgreSQL's
    ///     <c>40001</c> (a serializable transaction that lost) as a <see cref="DbUpdateConcurrencyException" /> too. That one
    ///     stays as it is, so the retrying strategy around the save or the <c>Db.Transaction</c> block runs it again.
    /// </remarks>
    internal static async Task SaveAsync(DbContext context, CancellationToken cancellationToken)
    {
        try
        {
            await SaveUnit.SaveAsync(context, cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException stale) when (!IsTransient(stale))
        {
            throw Refusal(stale);
        }
    }

    private static bool IsTransient(DbUpdateConcurrencyException failure) =>
        failure.InnerException is DbException { IsTransient: true };
}
