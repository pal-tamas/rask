using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     Recognises a provider's "unique index violated" error and finds the index it is about.
/// </summary>
/// <remarks>
///     <para>
///         By the provider's own code first, never by the text of a message that a server may localise:
///         SQLSTATE <c>23505</c> on PostgreSQL, error <c>2601</c> / <c>2627</c> on SQL Server (which SqlClient
///         files under <c>Data["HelpLink.EvtID"]</c>), and SQLite's fixed, unlocalised
///         <c>UNIQUE constraint failed</c>. Nothing here references a provider package, so it works under a
///         plain <c>UseSqlServer</c> as it does under <c>UseRaskSqlServer</c>.
///     </para>
///     <para>
///         The index is then found by NAME — the constraint PostgreSQL reports, the quoted identifier in SQL
///         Server's message — or, on SQLite, which names no index, by the table and columns it lists. The
///         conflicting VALUE, which SQL Server appends to its message, is never read.
///     </para>
/// </remarks>
internal static class UniqueViolation
{
    /// <summary>
    ///     The annotation of the index a <c>Unique</c> value makes: the property's display name, which its
    ///     sentence is said of (<see cref="UniqueNaming.MessageOf" />).
    /// </summary>
    internal const string Annotation = "Rask:Unique";

    /// <summary>The annotation of a unique index Rask itself declares with a sentence of its own (<c>InForceWhile</c>).</summary>
    internal const string MessageAnnotation = "Rask:ViolationMessage";

    /// <summary>Whether <paramref name="index" /> is unique and says something when it is violated.</summary>
    internal static bool Says(IReadOnlyIndex index) =>
        index.IsUnique &&
        (index.FindAnnotation(Annotation)?.Value is string || index.FindAnnotation(MessageAnnotation)?.Value is string || UniqueNaming.HasDefault(index));

    /// <summary>
    ///     The annotation naming the form fields its violation is shown under, comma-separated: the property, and each
    ///     reference the key names beside it — never the tenant, nor a child's parent.
    /// </summary>
    internal const string FieldAnnotation = "Rask:UniqueFields";

    private const string PostgresUniqueViolation = "23505";
    private const string SqlServerErrorNumber = "HelpLink.EvtID";
    private const string PostgresConstraintName = "ConstraintName";
    private const string SqliteMarker = "UNIQUE constraint failed: ";

    private static readonly string[] SqlServerUniqueViolations = ["2601", "2627"];
    private static readonly char[] Quotes = ['\'', '"'];

    /// <summary>
    ///     The validation failure <paramref name="failure" /> stands for, when it is the violation of a unique
    ///     index a <c>Unique</c> value made; otherwise null, and the failure stays as it is.
    /// </summary>
    internal static UnprocessableContent? Translate(DbContext? context, Exception? failure)
    {
        if (context is null ||
            failure is not DbUpdateException { InnerException: DbException provider } update ||
            !IsUniqueViolation(provider))
        {
            return null;
        }

        return Violated(provider, Candidates(context)) is { } index
            ? new FieldsRefused([FailureOf(index, RowsOf(context, update, index), UniqueNaming.MessageOf(index))], failure)
            : null;
    }

    /// <summary>
    ///     <paramref name="violation" /> — the sentence a refused save was answered with — in the value's own words about the
    ///     stored row it clashed with (<c>UniqueRefused&lt;THolder&gt;</c>): read after the database refused the save, through
    ///     the save's own connection and transaction (<see cref="UniqueHolders" />). <paramref name="violation" /> as it is
    ///     when <paramref name="failure" /> is no such clash, when two rows of the save hold the value, or when no row of the
    ///     refused row's tenant is found.
    /// </summary>
    internal static async Task<Exception> NamedAsync(DbContext? context, Exception? failure, Exception violation, CancellationToken cancellationToken)
    {
        if (context is null ||
            failure is not DbUpdateException { InnerException: DbException provider } update ||
            !IsUniqueViolation(provider) ||
            Violated(provider, Candidates(context)) is not { } index)
        {
            return violation;
        }

        if (SavedRows.Of(context) is not null && await EveryRowAsync(context, index, cancellationToken).ConfigureAwait(false) is { Count: > 0 } every)
        {
            return new FieldsRefused(every, failure);
        }

        if (UniqueNaming.HolderOf(index) is null || LaterOfTheSave(context, index).Count > 0)
        {
            return violation;
        }

        var named = new List<FieldFailure>();
        var unnamed = new List<string>();
        foreach (var row in Written(update, index))
        {
            var place = RowPath.Of(context, row);
            var said = await UniqueHolders.SentenceAsync(context, index, name => row.Property(name).CurrentValue, SelfKey(row), cancellationToken)
                .ConfigureAwait(false);
            if (said is not null)
            {
                named.Add(FailureOf(index, [place], said));
            }
            else
            {
                unnamed.Add(place);
            }
        }

        if (named.Count == 0)
        {
            return violation;
        }

        if (unnamed.Count > 0)
        {
            named.Add(FailureOf(index, [.. unnamed.Distinct(StringComparer.Ordinal)], UniqueNaming.MessageOf(index)));
        }

        return new FieldsRefused(named, failure);
    }

    // Every row of a save of many whose values for the index an earlier row or a stored one holds, asked as a dry run asks
    // it: the database stopped at the first, and a batch of rows it refused does not say which. Empty when it cannot be asked.
    private static async Task<List<FieldFailure>> EveryRowAsync(DbContext context, IIndex index, CancellationToken cancellationToken)
    {
        if (IndexProperties.Scalars<IProperty>(index.Properties) is not { } properties || properties.Any(static p => p.DeclaringType is IComplexType))
        {
            return [];
        }

        using var principals = TrackedPrincipals.During(context);
        var places = new RowPlaces(context);
        var rows = context.ChangeTracker.Entries()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified && index.DeclaringEntityType.IsAssignableFrom(entry.Metadata))
            .Select(entry => (entry, new List<IIndex> { index }))
            .ToList();
        try
        {
            if (!AmbientTransaction.HasEnded)
            {
                return await AskedAsync(context).ConfigureAwait(false);
            }

            // No transaction is left to ask in: on a connection of its own, as the row it clashed with is read (UniqueHolders).
            using var left = AmbientTransaction.LeaveIfEnded();
            if (NoOverlapViolation.Fresh(context) is not { } fresh)
            {
                return [];
            }

            await using (fresh.ConfigureAwait(false))
            {
                return await AskedAsync(fresh).ConfigureAwait(false);
            }
        }
        catch (Exception lookup) when (lookup is DbException or InvalidOperationException)
        {
            // What the database said is still true: the lookup only adds the rows.
            return [];
        }

        Task<List<FieldFailure>> AskedAsync(DbContext store) =>
            UniqueRulesOfSave.FailuresAsync(store, rows, static (row, name) => row.Property(name).CurrentValue, places.Of, cancellationToken);
    }

    // A changed row's own key, so it is not its own holder; a new row has none stored.
    private static List<object?>? SelfKey(EntityEntry row) =>
        row.State == EntityState.Modified ? row.Metadata.FindPrimaryKey()?.Properties.Select(p => row.Property(p.Name).CurrentValue).ToList() : null;

    private static IEnumerable<EntityEntry> Written(DbUpdateException failure, IIndex index) =>
        failure.Entries.Where(entry => entry.State is EntityState.Added or EntityState.Modified &&
                                       index.DeclaringEntityType.IsAssignableFrom(entry.Metadata));

    // A member of a complex property is read through it.
    private static object? ValueOf(EntityEntry row, IReadOnlyProperty property) =>
        property.DeclaringType is IReadOnlyComplexType complex
            ? row.ComplexProperty(complex.ComplexProperty.Name).Property(property.Name).CurrentValue
            : row.Property(property.Name).CurrentValue;

    /// <summary>
    ///     The same for an <c>ExecuteUpdate</c> the database refused, which no save surrounds: the failure is the
    ///     provider's own, and the rows it wrote are no entries, so the message is the root's — under the index's fields.
    /// </summary>
    internal static UnprocessableContent? TranslateCommand(DbContext? context, Exception? failure) =>
        context is not null &&
        failure is DbException provider &&
        IsUniqueViolation(provider) &&
        Violated(provider, Candidates(context)) is { } index
            ? new FieldsRefused([FailureOf(index)], failure)
            : null;

    /// <summary>
    ///     Whether <paramref name="failure" /> is the provider's own unique violation of one of <paramref name="indexes" /> —
    ///     an index with no message, which <see cref="Translate" /> leaves as the provider's error.
    /// </summary>
    internal static bool IsViolationOf(Exception failure, List<IIndex> indexes) =>
        failure is DbUpdateException { InnerException: DbException provider } &&
        IsUniqueViolation(provider) &&
        Violated(provider, indexes) is not null;

    private static List<IIndex> Candidates(DbContext context) =>
        [.. context.Model.GetEntityTypes()
            .SelectMany(static type => type.GetIndexes())
            .Where(static index => Says(index) || KeptAsEfIndex(index))];

    /// <summary>
    ///     A unique index the app declares through EF Core's builder on a row of its aggregates — one no unique value
    ///     says (several values of the row, two keys to one aggregate, a one-to-one reference: RASK325 leaves those): its
    ///     violation is the same field-level refusal, under its fields, said with their display names
    ///     (<see cref="UniqueNaming.MessageOf" />). Never a table that says <c>IInfrastructure</c>, nor the app's accounts:
    ///     Rask's own code saving those catches the provider's error itself (two registrations of one address).
    /// </summary>
    internal static bool KeptAsEfIndex(IReadOnlyIndex index) =>
        index.IsUnique &&
        index.DeclaringEntityType.ClrType is var type &&
        typeof(IEntity).IsAssignableFrom(type) &&
        !typeof(IInfrastructure).IsAssignableFrom(type) &&
        !typeof(IUser).IsAssignableFrom(type);

    // Where the rows the failed command wrote sit on their aggregate's form: "" for a root, "Shelves[2]." for a child.
    // Only an added or changed row can collide. Two rows of the save holding one value: the later on the form, the one
    // entered second, whichever the database wrote first. Otherwise several, and the error does not say which, take one each.
    private static List<string> RowsOf(DbContext context, DbUpdateException failure, IIndex index)
    {
        if (LaterOfTheSave(context, index) is { Count: > 0 } later)
        {
            return later;
        }

        var rows = Written(failure, index)
            .Select(entry => RowPath.Of(context, entry))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        return rows.Count == 0 ? [""] : rows;
    }

    // The places of the rows the save writes whose values for the index an earlier row of the save, on the form, holds.
    private static List<string> LaterOfTheSave(DbContext context, IIndex index)
    {
        if (IndexProperties.Scalars<IProperty>(index.Properties) is not { } properties)
        {
            return [];
        }

        var written = context.ChangeTracker.Entries()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified && index.DeclaringEntityType.IsAssignableFrom(entry.Metadata))
            .ToList();
        if (written.Count < 2)
        {
            return [];
        }

        var places = new RowPlaces(context);
        var held = new HashSet<object?[]>(SavedValues.For(context));
        var later = new List<string>();
        foreach (var (row, place) in written.Select(row => (Row: row, Place: places.Of(row))).OrderBy(static r => r.Place, RowPlaces.Order))
        {
            var values = properties.Select(property => ValueOf(row, property)).ToArray();
            if (!values.Contains(null) && DeclaredUniqueRules.Kept(index, name => row.Property(name).CurrentValue) && !held.Add(values))
            {
                later.Add(place);
            }
        }

        return [.. later.Distinct(StringComparer.Ordinal)];
    }

    private static bool IsUniqueViolation(DbException provider) =>
        string.Equals(provider.SqlState, PostgresUniqueViolation, StringComparison.Ordinal) ||
        SqlServerUniqueViolations.Contains(provider.Data[SqlServerErrorNumber]?.ToString(), StringComparer.Ordinal) ||
        provider.Message.Contains(SqliteMarker, StringComparison.Ordinal);

    private static IIndex? Violated(DbException provider, List<IIndex> candidates)
    {
        if (provider.Data[PostgresConstraintName] is string constraint)
        {
            return candidates.Find(index => Named(index, constraint));
        }

        var marker = provider.Message.IndexOf(SqliteMarker, StringComparison.Ordinal);
        if (marker >= 0)
        {
            var columns = SqliteColumns(provider.Message, marker + SqliteMarker.Length);

            // Then without the tenant Rask put in front: a table that already existed may hold the index as the
            // app declared it, and SQLite names the columns it has rather than the index the model has.
            return candidates.Find(index => string.Equals(ColumnsOf(index, tenant: true), columns, StringComparison.Ordinal)) ??
                   candidates.Find(index => string.Equals(ColumnsOf(index, tenant: false), columns, StringComparison.Ordinal));
        }

        // The first quoted identifier that is one of OUR index names. The object and the index are named before
        // the duplicate key value, so a value that happens to spell an index name is never reached.
        foreach (var quoted in provider.Message.Split(Quotes))
        {
            if (candidates.Find(index => Named(index, quoted)) is { } index)
            {
                return index;
            }
        }

        return null;
    }

    private static bool Named(IIndex index, string name) =>
        string.Equals(index.GetDatabaseName(), name, StringComparison.Ordinal);

    // "…: 'UNIQUE constraint failed: Destinations.Name, Destinations.TenantId'." → "Destinations.Name, Destinations.TenantId"
    private static string SqliteColumns(string message, int start)
    {
        var end = message.IndexOf('\'', start);
        return end < 0 ? message[start..] : message[start..end];
    }

    private static string ColumnsOf(IIndex index, bool tenant)
    {
        var table = index.DeclaringEntityType.GetTableName();
        var store = StoreObjectIdentifier.Create(index.DeclaringEntityType, StoreObjectType.Table);

        return string.Join(
            ", ",
            index.Properties.OfType<IProperty>()
                .Where(p => tenant || !string.Equals(p.Name, Columns.TenantId, StringComparison.Ordinal))
                .Select(p => $"{table}.{(store is { } at ? p.GetColumnName(at) : p.GetColumnName())}"));
    }

    /// <summary>
    ///     What the violation of <paramref name="index" /> says: its message, over the field <c>Field("…")</c> named or
    ///     else every property the index names in index order — the tenant aside, which is never a field — and found by
    ///     the index's name.
    /// </summary>
    internal static FieldFailure FailureOf(IReadOnlyIndex index) => FailureOf(index, [""]);

    /// <summary>The same, under each of <paramref name="rows" /> — what leads to the row on its form, or <c>""</c>.</summary>
    internal static FieldFailure FailureOf(IReadOnlyIndex index, IReadOnlyList<string> rows) =>
        FailureOf(index, rows, UniqueNaming.MessageOf(index));

    /// <summary>The same, saying <paramref name="message" /> — the row it collided with named (<see cref="UniqueNaming" />).</summary>
    internal static FieldFailure FailureOf(IReadOnlyIndex index, IReadOnlyList<string> rows, string message)
    {
        var fields = FieldsOf(index);

        return new(
            message,
            [.. rows.SelectMany(row => fields.Select(field => row + field))],
            Source: index.GetDatabaseName());
    }

    private static List<string> FieldsOf(IReadOnlyIndex index) =>
        index.FindAnnotation(FieldAnnotation)?.Value is string fields
            ? [.. fields.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)]
            : [.. index.Properties
                .Where(static p => p.DeclaringType is not IReadOnlyEntityType || !string.Equals(p.Name, Columns.TenantId, StringComparison.Ordinal))
                .Select(PathOf)];

    // A member of a complex property is the form's `Km.Start`, not its bare `Start`.
    private static string PathOf(IReadOnlyPropertyBase property)
    {
        var path = new List<string> { BelongsToRelationships.FieldOf(property) };
        for (var type = property.DeclaringType; type is IReadOnlyComplexType complex; type = complex.ComplexProperty.DeclaringType)
        {
            path.Insert(0, complex.ComplexProperty.Name);
        }

        return string.Join('.', path);
    }
}
