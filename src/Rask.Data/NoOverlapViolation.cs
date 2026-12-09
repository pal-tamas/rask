using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     Recognises the refusal of a <c>b.NoOverlap(…)</c> rule on each provider, and answers it with the rule's message
///     under its field — the failure a form shows, as a <c>Unique&lt;T&gt;</c> value's is.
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

        var entries = update.Entries
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified && violated.Entity.IsAssignableFrom(entry.Metadata))
            .ToList();

        if (FailuresNaming(context, violated.Entity, violated.Rule, entries) is { Count: > 0 } named)
        {
            return new FieldsRefused([.. named], failure);
        }

        var rows = entries.Select(entry => RowPath.Of(context, entry)).Distinct(StringComparer.Ordinal).ToList();
        return new FieldsRefused(
            [FailureOf(violated.Rule, rows.Count == 0 ? [""] : rows, NoOverlapNaming.Unnamed(violated.Entity, violated.Rule))], failure);
    }

    // For a rule that names the row it overlaps: each written row that overlaps a stored one, under its own place, with
    // the row it overlaps named — one failure per sentence. Empty when the rule names none, or no stored row is found.
    private static List<FieldFailure> FailuresNaming(DbContext context, IEntityType entity, NoOverlapRule rule, List<EntityEntry> entries)
    {
        if (NoOverlapNaming.Of(entity, rule.Name) is null)
        {
            return [];
        }

        var named = new List<(string Row, string Said)>();
        foreach (var entry in entries)
        {
            if (NoOverlapRulesOfSave.Held(entry, rule, static (row, name) => row.Property(name).CurrentValue) is { } held &&
                NoOverlapNaming.Named(entry.Metadata, rule, held, Self(entry)) is { } said)
            {
                named.Add((RowPath.Of(context, entry), said));
            }
        }

        return
        [
            .. named.GroupBy(static n => n.Said, StringComparer.Ordinal)
                .Select(said => FailureOf(rule, [.. said.Select(static n => n.Row).Distinct(StringComparer.Ordinal)], said.Key)),
        ];
    }

    private static List<IReadOnlyList<(IReadOnlyProperty Property, object? Value)>> Self(EntityEntry entry) =>
        entry.Metadata.FindPrimaryKey() is { } key
            ? [[.. key.Properties.Select(p => ((IReadOnlyProperty)p, entry.Property(p.Name).CurrentValue))]]
            : [];

    /// <summary>The same for an <c>ExecuteUpdate</c> the database refused: no entries, so under the root's field.</summary>
    internal static UnprocessableContent? TranslateCommand(DbContext? context, Exception? failure) =>
        context is not null && failure is DbException provider && Violated(context, provider) is { } violated
            ? new FieldsRefused([FailureOf(violated.Rule, [""], NoOverlapNaming.Unnamed(violated.Entity, violated.Rule))], failure)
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
