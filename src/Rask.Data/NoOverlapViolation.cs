using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     Recognises the refusal of an exclusive range's rule on each provider, and answers it with the rule's message
///     under its field — the failure a form shows, as an <c>IUnique</c> value's is.
/// </summary>
/// <remarks>
///     By what the database itself says, never by a localised text: PostgreSQL's SQLSTATE <c>23P01</c> and the
///     constraint it names, SQL Server's error <see cref="NoOverlapSql.SqlServerError" /> whose message is the rule's name
///     (the trigger's own <c>THROW</c>), and the <c>RAISE</c> text SQLite's trigger writes. Nothing here references a
///     provider package.
/// </remarks>
internal static class NoOverlapViolation
{
    private const string PostgresExclusionViolation = "23P01";
    private const string PostgresConstraintName = "ConstraintName";
    private const string SqlServerErrorNumber = "HelpLink.EvtID";
    private const string SqliteMarker = "rask no overlap: ";

    /// <summary>The validation failure a failed save stands for, when a rule refused it; otherwise null.</summary>
    internal static UnprocessableContent? Translate(DbContext? context, Exception? failure)
    {
        if (context is null || failure is not DbUpdateException { InnerException: DbException provider } update ||
            Violated(context, provider) is not { } violated)
        {
            return null;
        }

        var rows = update.Entries
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified && violated.Entity.IsAssignableFrom(entry.Metadata))
            .Select(entry => RowPath.Of(context, entry))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return new FieldsRefused([FailureOf(violated.Rule, rows.Count == 0 ? [""] : rows, Said(violated.Rule))], failure);
    }

    /// <summary>
    ///     <paramref name="violation" /> — the plain sentence a refused save was answered with — naming the row the save's
    ///     range met: asked, after the database refused it and the save's transaction ended, through a fresh context of
    ///     <paramref name="context" />'s own type and options, as a form's dry run asks it. <paramref name="violation" /> as
    ///     it is when none is found — another save got there at the same moment and is not visible yet, or a context that
    ///     cannot be made again — or when <paramref name="failure" /> is no overlap.
    /// </summary>
    internal static async Task<Exception> NamedAsync(DbContext? context, Exception? failure, Exception violation, CancellationToken cancellationToken)
    {
        if (context is null || failure is not DbUpdateException { InnerException: DbException provider } || Violated(context, provider) is not { } violated)
        {
            return violation;
        }

        var rows = NoOverlapRulesOfSave.Touched(context)
            .Where(t => violated.Entity.IsAssignableFrom(t.Row.Metadata) && t.Rules.Contains(violated.Rule))
            .Select(t => (t.Row, new List<NoOverlapRule> { violated.Rule }))
            .ToList();
        if (rows.Count == 0)
        {
            return violation;
        }

        try
        {
            if (Fresh(context) is not { } store)
            {
                return violation;
            }

            await using (store.ConfigureAwait(false))
            {
                var failures = await NoOverlapRulesOfSave.FailuresAsync(
                    context, rows, static (row, name) => row.Property(name).CurrentValue, row => RowPath.Of(context, row), cancellationToken, store)
                    .ConfigureAwait(false);
                return failures.Count > 0 ? new FieldsRefused(failures, failure) : violation;
            }
        }
        catch (Exception lookup) when (lookup is DbException or InvalidOperationException)
        {
            // The plain sentence is still true: the lookup only adds the name.
            return violation;
        }
    }

    // A new context of the refused one's own type and options — its own connection, outside the save's transaction — or
    // null for a type whose constructor takes more than its options.
    [UnconditionalSuppressMessage("Trimming", "IL2075",
        Justification = "A DbContext type the app registered, whose constructors EF Core's own factory keeps.")]
    private static DbContext? Fresh(DbContext context)
    {
        var options = context.GetService<IDbContextOptions>();
        var made = context.GetType().GetConstructors().FirstOrDefault(c =>
            c.GetParameters() is [var only] && only.ParameterType.IsInstanceOfType(options));
        return made?.Invoke([options]) as DbContext;
    }

    /// <summary>
    ///     What a refusal of <paramref name="rule" /> says: the strings catalog's <c>ValidationOverlaps</c> in the reader's
    ///     language, or the rule's own sentence.
    /// </summary>
    internal static string Said(NoOverlapRule rule) =>
        string.Equals(rule.Message, ModelSentences.OverlapsMessage, StringComparison.Ordinal) ? ModelSentences.Overlaps() : rule.Message;

    /// <summary>The same for an <c>ExecuteUpdate</c> the database refused: no entries, so under the root's field.</summary>
    internal static UnprocessableContent? TranslateCommand(DbContext? context, Exception? failure) =>
        context is not null && failure is DbException provider && Violated(context, provider) is { } violated
            ? new FieldsRefused([FailureOf(violated.Rule, [""], Said(violated.Rule))], failure)
            : null;

    /// <summary>
    ///     The failure <paramref name="rule" /> answers with, saying <paramref name="message" />, for each of
    ///     <paramref name="rows" /> — what leads to the row on its aggregate's form, or <c>""</c>.
    /// </summary>
    /// <remarks>
    ///     A root's row is told under the range's field (<c>Period</c>). A child's row is told under the collection that
    ///     holds it (<c>Chips</c>), where a form lists the rows — a hold is a conflict between rows, not a slip of one
    ///     field — with its range marked (<c>Chips[2].Period</c>).
    /// </remarks>
    internal static FieldFailure FailureOf(NoOverlapRule rule, IReadOnlyList<string> rows, string message)
    {
        var under = rows.Select(row => Collection(row) ?? row + rule.Field).Distinct(StringComparer.Ordinal).ToList();
        var marked = rows.Where(row => Collection(row) is not null).Select(row => row + rule.Field).ToList();
        return new(message, under, marked.Count > 0 ? marked : null, Source: rule.Name);
    }

    // The collection a child's row sits in: `Chips` of `Chips[2].`, `Pistols[1].Parts` of `Pistols[1].Parts[0].`; null
    // for a root.
    private static string? Collection(string row) =>
        row.EndsWith("].", StringComparison.Ordinal) && row.LastIndexOf('[') is > 0 and var at ? row[..at] : null;

    private static (IEntityType Entity, NoOverlapRule Rule)? Violated(DbContext context, DbException provider)
    {
        if (Named(provider) is not { } name)
        {
            return null;
        }

        foreach (var entityType in context.Model.GetEntityTypes())
        {
            foreach (var rule in NoOverlapRule.Of(entityType))
            {
                if (string.Equals(rule.Name, name, StringComparison.Ordinal))
                {
                    return (entityType, rule);
                }
            }
        }

        return null;
    }

    // The rule's name, as the provider reports the refusal — or null for any other failure.
    private static string? Named(DbException provider)
    {
        if (string.Equals(provider.SqlState, PostgresExclusionViolation, StringComparison.Ordinal))
        {
            return provider.Data[PostgresConstraintName] as string;
        }

        if (string.Equals(provider.Data[SqlServerErrorNumber]?.ToString(), NoOverlapSql.SqlServerError.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal))
        {
            // SqlException joins every error of the batch, one a line: the trigger's THROW is the first.
            return provider.Message.Split('\n', 2)[0].Trim();
        }

        var at = provider.Message.IndexOf(SqliteMarker, StringComparison.Ordinal);
        if (at < 0)
        {
            return null;
        }

        // Microsoft.Data.Sqlite wraps the RAISE text as "SQLite Error 19: '<text>'.": the name runs to the closing quote.
        var start = at + SqliteMarker.Length;
        var end = provider.Message.IndexOf('\'', start);
        return end < 0 ? provider.Message[start..].Trim() : provider.Message[start..end];
    }
}
