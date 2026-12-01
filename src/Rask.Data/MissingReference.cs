using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using Rask.Cqrs;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     Recognises a provider's "this key points nowhere" error on a row a save inserted or changed and puts it under the
///     reference that points nowhere — <c>Vehicle</c>, <c>Axles[1].DepotId</c> — in its sentence: the relationship's
///     <c>WhenMissing("…")</c>, else the referenced entity's, else "No such vehicle." (<see cref="MissingSentence" />).
/// </summary>
/// <remarks>
///     <para>
///         Every reference is checked this way, with nothing asked before the save: the database's own foreign key is the
///         check, and only a refusal costs anything. A reference to a tenant's row is asked before the save as well
///         (<see cref="ReferencedTenantCheck" />), since the key alone would take another tenant's row; both say the same
///         sentence, so the answer never tells another tenant's row from none.
///     </para>
///     <para>
///         By the provider's own code (<see cref="ReferencedDelete.IsForeignKeyViolation" />). PostgreSQL and SQL Server
///         name the constraint; where that leaves one reference, it is the answer. Otherwise — SQLite names none, or the
///         save set the same key on several rows — the database is asked which keys point nowhere
///         (<see cref="MissingReferenceProbe" />), once, after the refusal. A key the save sets to a row it tracks is not a
///         suspect. SQL Server's CHECK constraint shares the code and is left as it is.
///     </para>
/// </remarks>
internal static class MissingReference
{
    private const string SqlServerCheck = "CHECK constraint";
    private const string PostgresConstraintName = "ConstraintName";
    private const string SqlServerErrorNumber = "HelpLink.EvtID";

    private static readonly char[] Quotes = ['\'', '"'];

    /// <summary>
    ///     The validation failure <paramref name="failure" /> stands for, when it is an insert or update the database refused
    ///     because a key it sets points nowhere; otherwise null, and the failure stays as it is.
    /// </summary>
    internal static RaskValidationException? Translate(DbContext? context, Exception? failure)
    {
        if (context is null ||
            failure is not DbUpdateException { InnerException: DbException provider } update ||
            !ReferencedDelete.IsForeignKeyViolation(provider) ||
            provider.Message.Contains(SqlServerCheck, StringComparison.Ordinal))
        {
            return null;
        }

        var suspects = Suspects(context, update);
        // A name the model does not know — a table older than its model — narrows nothing: the database is asked instead.
        if (Named(provider) is { } named &&
            suspects.Where(s => string.Equals(s.Key.GetConstraintName(), named, StringComparison.Ordinal)).ToList() is { Count: > 0 } narrowed)
        {
            suspects = narrowed;
        }

        var failures = Failures(context, suspects);
        return failures.Count > 0 ? new RaskValidationException(failures, failure) : null;
    }

    private static List<FieldFailure> Failures(DbContext context, List<(EntityEntry Entry, IForeignKey Key, object?[] Values)> suspects)
    {
        if (suspects is [var only])
        {
            return [FailureOf(context, only)];
        }

        if (suspects.Count == 0)
        {
            return [];
        }

        var missing = Asking(() => MissingReferenceProbe.Missing(context, [.. suspects.Select(static s => (s.Key, s.Values))]));
        if (missing is null)
        {
            // Not asked: one reference among the suspects is still the answer, though not which row of it — nor which id.
            return suspects.DistinctBy(static s => s.Key).ToList() is [var named]
                ? [new FieldFailure(ReferencedTenantCheck.SentenceOf(named.Key, []), [], Source: named.Key.GetConstraintName())]
                : [];
        }

        var said = new HashSet<string>(StringComparer.Ordinal);
        var failures = new List<FieldFailure>();
        for (var i = 0; i < suspects.Count; i++)
        {
            if (missing.Contains(i) && FailureOf(context, suspects[i]) is var found &&
                said.Add(string.Join('\u001f', found.Fields)))
            {
                failures.Add(found);
            }
        }

        return failures;
    }

    private static FieldFailure FailureOf(DbContext context, (EntityEntry Entry, IForeignKey Key, object?[] Values) suspect) =>
        new(ReferencedTenantCheck.SentenceOf(suspect.Key, suspect.Values), ReferencedTenantCheck.FieldsOf(context, suspect.Entry, suspect.Key),
            Source: suspect.Key.GetConstraintName());

    // Every key an inserted or changed row of the failed command sets to a row the context does not track.
    private static List<(EntityEntry Entry, IForeignKey Key, object?[] Values)> Suspects(DbContext context, DbUpdateException update)
    {
        var entries = update.Entries.Count > 0 ? update.Entries : context.ChangeTracker.Entries().ToList();
        var suspects = new List<(EntityEntry, IForeignKey, object?[])>();

        foreach (var entry in entries.Where(static e => e.State is EntityState.Added or EntityState.Modified))
        {
            foreach (var key in entry.Metadata.GetForeignKeys().Where(static k => !k.IsOwnership))
            {
                if (ReferencedTenantCheck.SetBy(entry, key) is { } values && TrackedPrincipals.Find(context, key, values) is null)
                {
                    suspects.Add((entry, key, values));
                }
            }
        }

        return suspects;
    }

    // PostgreSQL reports the constraint's name; SQL Server quotes it in its message. SQLite names none.
    private static string? Named(DbException provider)
    {
        if (provider.Data[PostgresConstraintName] is string reported)
        {
            return reported;
        }

        // "The INSERT statement conflicted with the FOREIGN KEY constraint "FK_x". The conflict occurred in database …":
        // the first quoted name is the constraint's.
        return provider.Data[SqlServerErrorNumber] is not null && provider.Message.Split(Quotes) is { Length: > 1 } parts ? parts[1] : null;
    }

    // A question that fails leaves the refusal as it would have been without it: never a second error over the first.
    private static HashSet<int>? Asking(Func<HashSet<int>?> ask)
    {
        try
        {
            return ask();
        }
        catch (DbException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
