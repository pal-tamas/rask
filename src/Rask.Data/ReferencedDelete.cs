using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     Recognises a provider's "this row is still referenced" error on a delete and finds the sentence the
///     model declared for it.
/// </summary>
/// <remarks>
///     <para>
///         By the provider's own code, as <see cref="UniqueViolation" /> does and for the same reason: SQLSTATE
///         <c>23503</c> on PostgreSQL — or <c>23001</c>, which it raises instead for a key declared
///         <c>ON DELETE RESTRICT</c>, the DDL EF Core's <c>DeleteBehavior.Restrict</c> becomes there —, error
///         <c>547</c> on SQL Server, and SQLite's fixed
///         <c>FOREIGN KEY constraint failed</c>. Those codes also cover the other side — a row inserted with a
///         key that points nowhere — and, on SQL Server, a CHECK constraint, so nothing is translated unless
///         the command that failed was deleting a row.
///     </para>
///     <para>
///         PostgreSQL and SQL Server name the constraint; SQLite names nothing, so the database is asked which
///         relationship still holds a row onto the deleted ones (<see cref="ReferenceProbe" />) and the answer is the
///         one the other two give. Where the answer would still be a guess between two sentences, the provider's
///         exception stays as it is.
///     </para>
///     <para>
///         A save's delete and an <c>ExecuteDelete</c> are answered alike: the first by the entries it deleted, the
///         second by the statement that failed.
///     </para>
/// </remarks>
internal static class ReferencedDelete
{
    /// <summary>The foreign key annotation <c>OnDelete(behavior, "…")</c> writes.</summary>
    internal const string RelationshipAnnotation = "Rask:ReferencedDeleteMessage";

    private const string PostgresForeignKeyViolation = "23503";
    private const string PostgresRestrictViolation = "23001";
    private const string SqlServerConstraintConflict = "547";
    private const string SqlServerErrorNumber = "HelpLink.EvtID";
    private const string PostgresConstraintName = "ConstraintName";
    private const string SqliteMarker = "FOREIGN KEY constraint failed";
    private const string PostgresTableName = "TableName";
    private const string PostgresSchemaName = "SchemaName";
    private const string SqlServerTable = "table \"";

    private static readonly char[] Quotes = ['\'', '"'];

    /// <summary>
    ///     The validation failure <paramref name="failure" /> stands for, when it is a delete the database
    ///     refused because of a reference the model has a sentence for; otherwise null, and the failure stays
    ///     as it is.
    /// </summary>
    internal static InUse? Translate(DbContext? context, Exception? failure)
    {
        if (failure is not DbUpdateException { InnerException: DbException provider } update ||
            !IsForeignKeyViolation(provider))
        {
            return null;
        }

        // The entries of the command that failed, not of the whole save: a row inserted with a dangling key
        // beside an unrelated delete is not a refused delete.
        var entries = update.Entries.Where(static entry => entry.State == EntityState.Deleted).ToList();
        var deleted = entries.Select(static entry => entry.Metadata).Distinct().ToList();
        Func<List<IForeignKey>, (bool Asked, IForeignKey? Key)>? ask =
            context is null ? null : keys => Asking(() => ReferenceProbe.Ask(context, keys, entries));
        Func<List<ReferenceProbe.Link>, ReferenceProbe.Link?>? askLinks =
            context is null ? null : links => Asking(() => ReferenceProbe.Ask(context, links, entries)).Key;

        return deleted.Count > 0 && Refusal(provider, deleted, ask, askLinks) is { } refusal
            ? new InUse([refusal], failure)
            : null;
    }

    /// <summary>
    ///     The same for an <c>ExecuteDelete</c> the database refused: <paramref name="command" /> is the statement that
    ///     failed, and says which table it was deleting from.
    /// </summary>
    internal static InUse? Translate(DbContext? context, DbCommand command, Exception? failure)
    {
        if (context is null ||
            failure is not DbException provider ||
            !IsForeignKeyViolation(provider) ||
            BulkDelete.Parse(command.CommandText) is not { } delete)
        {
            return null;
        }

        var deleted = delete.TypesIn(context.Model);

        return deleted.Count > 0 &&
               Refusal(
                   provider,
                   deleted,
                   keys => Asking(() => ReferenceProbe.Ask(context, keys, command, delete)),
                   links => Asking(() => ReferenceProbe.Ask(context, links, command, delete)).Key) is { } refusal
            ? new InUse([refusal], failure)
            : null;
    }

    // A question that fails leaves the refusal as it would have been without it: never a second error over the first.
    private static (bool Asked, T? Key) Asking<T>(Func<(bool Asked, T? Key)> ask)
        where T : class
    {
        try
        {
            return ask();
        }
        catch (DbException)
        {
            return (false, null);
        }
        catch (InvalidOperationException)
        {
            return (false, null);
        }
        catch (ArgumentException)
        {
            return (false, null);
        }
    }

    internal static bool IsForeignKeyViolation(DbException provider) =>
        string.Equals(provider.SqlState, PostgresForeignKeyViolation, StringComparison.Ordinal) ||
        string.Equals(provider.SqlState, PostgresRestrictViolation, StringComparison.Ordinal) ||
        string.Equals(provider.Data[SqlServerErrorNumber]?.ToString(), SqlServerConstraintConflict, StringComparison.Ordinal) ||
        provider.Message.Contains(SqliteMarker, StringComparison.Ordinal);

    private static FieldFailure? Refusal(
        DbException provider,
        List<IEntityType> deleted,
        Func<List<IForeignKey>, (bool Asked, IForeignKey? Key)>? ask,
        Func<List<ReferenceProbe.Link>, ReferenceProbe.Link?>? askLinks)
    {
        var referencing = deleted.SelectMany(static type => type.GetReferencingForeignKeys()).Distinct().ToList();
        var reported = provider.Data[PostgresConstraintName] as string;

        if (Violated(provider, reported, referencing) is { } violated)
        {
            return Answer(violated);
        }

        // A constraint was named and the model does not know it — a table that is not mapped — so no
        // relationship's sentence is borrowed for it. Where nothing is named (SQLite) the database is asked which
        // relationship still holds a row, so the answer is the one SQL Server and PostgreSQL give; none of them is a
        // table the model does not map. Only when it cannot be asked is the one relationship that has a sentence
        // taken to be the one that refused.
        if (!NamesItsConstraint(provider))
        {
            var (asked, holding) = ask?.Invoke(ReferenceProbe.Refusing(deleted)) ?? (false, null);
            if (holding is not null)
            {
                return Answer(holding);
            }

            if (!asked && referencing.Where(HasSentence).ToList() is [var only])
            {
                return Answer(only);
            }
        }

        if (deleted is not [var one])
        {
            return null;
        }

        // A table no relationship of the model's points from — Rask's own reference to the tenant, or a key the database
        // names that the deleted type's relationships do not hold — is named by the entity mapped to it. Only a table the
        // model does not map at all leaves no names to say, and the neutral sentence.
        return Holder(provider, reported, one, askLinks) is { } holder
            ? About(InUseBy(one, holder), reported ?? one.ShortName())
            : About(ModelSentences.InUse(), reported ?? one.ShortName());
    }

    // The entity whose table still holds a row onto the deleted one, where its relationships did not say: by the
    // constraint the database named, by the table it named, or — SQLite naming none — asked over the tenant references.
    private static IReadOnlyEntityType? Holder(
        DbException provider, string? reported, IEntityType deleted, Func<List<ReferenceProbe.Link>, ReferenceProbe.Link?>? askLinks)
    {
        var tenants = ReferenceProbe.TenantHolders(deleted);
        if (!NamesItsConstraint(provider))
        {
            return tenants.Count > 0 ? askLinks?.Invoke(tenants)?.Holder : null;
        }

        string[] names = reported is null ? provider.Message.Split(Quotes) : [reported];
        foreach (var name in names)
        {
            if (tenants.Find(link => string.Equals(link.Name, name, StringComparison.Ordinal)) is { } tenant)
            {
                return tenant.Holder;
            }

            if (deleted.Model.GetEntityTypes().SelectMany(static type => type.GetDeclaredForeignKeys()).FirstOrDefault(key => Named(key, name)) is { } key)
            {
                return key.DeclaringEntityType;
            }
        }

        return TableOf(provider) is { } table ? MappedTo(deleted.Model, table.Name, table.Schema) : null;
    }

    // The table the database says holds the row: PostgreSQL's TableName; SQL Server's `table "dbo.Voyage"` in its message.
    private static (string Name, string? Schema)? TableOf(DbException provider)
    {
        if (provider.Data[PostgresTableName] is string table)
        {
            return (table, provider.Data[PostgresSchemaName] as string);
        }

        var at = provider.Message.IndexOf(SqlServerTable, StringComparison.Ordinal);
        if (at < 0)
        {
            return null;
        }

        var start = at + SqlServerTable.Length;
        var end = provider.Message.IndexOf('"', start);
        if (end <= start)
        {
            return null;
        }

        var qualified = provider.Message[start..end];
        var dot = qualified.LastIndexOf('.');
        return dot < 0 ? (qualified, null) : (qualified[(dot + 1)..], qualified[..dot]);
    }

    private static IEntityType? MappedTo(IModel model, string table, string? schema) =>
        model.GetEntityTypes().FirstOrDefault(type =>
            string.Equals(type.GetTableName(), table, StringComparison.Ordinal) &&
            (schema is null || type.GetSchema() is not { } own || string.Equals(own, schema, StringComparison.Ordinal)));

    // "The partner cannot be deleted: a user refers to it." — of the two types' names.
    private static string InUseBy(IReadOnlyEntityType deleted, IReadOnlyEntityType holder) =>
        ModelSentences.InUseBy(
            DisplayNames.Lowered(DisplayNames.Of(deleted.ClrType)),
            DisplayNames.Lowered(DisplayNames.Of(AggregateOf(holder).ClrType)));

    // The database said — or was asked — which relationship: its sentence, never another's.
    private static FieldFailure Answer(IForeignKey violated) => About(SentenceFor(violated), violated.GetConstraintName());

    private static bool NamesItsConstraint(DbException provider) =>
        provider.Data[PostgresConstraintName] is string || provider.Data[SqlServerErrorNumber] is not null;

    // PostgreSQL reports the name. SQL Server quotes it in its message, beside the database, table and column.
    private static IForeignKey? Violated(DbException provider, string? reported, List<IForeignKey> referencing)
    {
        if (reported is not null)
        {
            return referencing.Find(key => Named(key, reported));
        }

        if (!NamesItsConstraint(provider))
        {
            return null;
        }

        foreach (var quoted in provider.Message.Split(Quotes))
        {
            if (referencing.Find(key => Named(key, quoted)) is { } key)
            {
                return key;
            }
        }

        return null;
    }

    private static bool Named(IForeignKey key, string name) =>
        string.Equals(key.GetConstraintName(), name, StringComparison.Ordinal);

    internal static string? SentenceOf(IReadOnlyForeignKey key) =>
        key.FindAnnotation(RelationshipAnnotation)?.Value as string;

    /// <summary>
    ///     What a delete refused by <paramref name="key" /> says: the relationship's own sentence, or else the one of the two
    ///     types' names — "The driver cannot be deleted: a delivery note refers to it. Delete or change that delivery note
    ///     first.", the referring row named after the aggregate it is part of.
    /// </summary>
    internal static string SentenceFor(IReadOnlyForeignKey key) =>
        SentenceOf(key) ?? InUseBy(key.PrincipalEntityType, key.DeclaringEntityType);

    // A child's row is the aggregate's it is part of: a delivery note's line is the delivery note's.
    private static IReadOnlyEntityType AggregateOf(IReadOnlyEntityType type)
    {
        for (var depth = 0; depth < 8 && type.GetForeignKeys().FirstOrDefault(ModelBuilderExtensions.IsChildKey) is { } parent; depth++)
        {
            type = parent.PrincipalEntityType;
        }

        return type;
    }

    /// <summary>Whether a delete refused by <paramref name="key" /> has a sentence of the relationship's own.</summary>
    internal static bool HasSentence(IReadOnlyForeignKey key) => SentenceOf(key) is not null;

    // About the delete as a whole: there is no field on a form to put it under.
    internal static FieldFailure About(string message, string? source) => new(message, [], Source: source);
}
