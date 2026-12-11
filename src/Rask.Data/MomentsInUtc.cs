using System.Text;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace Rask.Data;

/// <summary>
///     The rewrite of a column of moments, kept as the app's wall clock until Rask stored them as UTC, to the UTC instant
///     each row names: the step <c>RaskMigrationsModelDiffer</c> adds to the first migration after the change, for every
///     column the model now marks <see cref="Annotation" /> and the snapshot did not.
/// </summary>
/// <remarks>
///     <para>
///         In the migration it is a <see cref="SqlOperation" /> whose SQL is a comment naming the column — what
///         <c>dotnet ef migrations add</c> writes as <c>migrationBuilder.Sql("-- Rask: …")</c>. The ZONE the column's
///         wall clock was kept in is fixed into it as the migration is ADDED — the zone the app NAMES
///         (<c>AddRask(timeZone: …)</c>, <c>c.TimeZone</c>), never the adding machine's, which is refused instead,
///         <c>[dbo].[fuelings].[at].[Europe/Budapest]</c> — so applying it never depends on the zone of the process that
///         applies it: <c>TZ=UTC dotnet ef migrations script</c> writes the same <c>UPDATE</c>s as a Budapest laptop. The
///         provider's Rask migration SQL generator turns it into the <c>UPDATE</c> as the migration applies, so the rows are
///         rewritten in the migration's own transaction, once, with its history row. An app whose configured zone
///         (<c>AddRask(timeZone: …)</c>) is not the migration's is refused rather than rewritten in the wrong one.
///     </para>
///     <para>
///         The rule is the one a <c>Moment</c> follows: a wall time the clock showed twice is
///         its first occurrence, one it skipped moves forward — SQL Server's <c>AT TIME ZONE</c> rule, which its rewrite
///         uses.
///     </para>
/// </remarks>
internal static class MomentsInUtc
{
    /// <summary>
    ///     The property annotation that says the column keeps the moment as UTC, set where it once kept the wall clock
    ///     (<c>UtcMomentConvention</c>); the migration snapshot keeps it.
    /// </summary>
    internal const string Annotation = "Rask:MomentInUtc";

    /// <summary>
    ///     The property annotation that says the column holds the UTC instant as it was written, and is rewritten by no
    ///     migration: <c>b.StoredInUtc(f =&gt; f.FiledAt)</c>, kept by the migration snapshot.
    /// </summary>
    internal const string StoredInUtc = "Rask:StoredInUtc";

    // Opens with ExclusiveMigrations.Prefix: an older release beside it would go on writing wall-clock times into a
    // column that now holds UTC, so `rask db pending` marks the migration exclusive.
    private const string Prefix = "-- rask:exclusive — Rask: this column's moments, kept as the app's wall clock until now, are rewritten to UTC as the migration applies: ";

    /// <summary>The step that rewrites one column from the wall clock of <paramref name="zone" />, as it sits in a migration.</summary>
    internal static SqlOperation Rewriting(string table, string? schema, string column, TimeZoneInfo zone) =>
        new() { Sql = Prefix + Quoted(schema ?? "") + "." + Quoted(table) + "." + Quoted(column) + "." + Quoted(zone.Id) };

    /// <summary>
    ///     The column <paramref name="operation" /> rewrites and the id of the zone its wall clock was kept in — null for a
    ///     step written before the zone was fixed into it — or null for any other operation.
    /// </summary>
    internal static (string Table, string? Schema, string Column, string? Zone)? Of(MigrationOperation operation)
    {
        if (operation is not SqlOperation { Sql: { } sql } || !sql.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return null;
        }

        return Unquoted(sql[Prefix.Length..]) switch
        {
            [var schema, var table, var column] => (table, schema.Length == 0 ? null : schema, column, null),
            [var schema, var table, var column, var zone] => (table, schema.Length == 0 ? null : schema, column, zone),
            _ => null,
        };
    }

    /// <summary>
    ///     The zone a rewrite reads its column's wall clock in: the one fixed into the migration, never the applying
    ///     process's own.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     The app names a zone (<c>AddRask(timeZone: …)</c>) other than the migration's; or the step names none (it was
    ///     added before Rask fixed the zone into it) and the app names none either, so only the machine's zone is left.
    /// </exception>
    internal static TimeZoneInfo ZoneOf(string? id, string table, string column)
    {
        var configured = AmbientClock.ConfiguredZone;
        if (id is null)
        {
            return configured ?? (Clock.Zone is var current && current.BaseUtcOffset == TimeSpan.Zero && !current.SupportsDaylightSavingTime
                ? throw new InvalidOperationException(
                    $"The migration rewriting {table}.{column} from the wall clock to UTC names no zone (it was added before Rask "
                    + "wrote the zone into it), and the app names none: only this machine's UTC is left, which would rewrite "
                    + "nothing. Name the app's zone — AddRask(timeZone: \"Europe/Budapest\"), c.TimeZone on a RaskApp — or add the "
                    + "migration again with this Rask.")
                : current);
        }

        if (!TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone))
        {
            throw new InvalidOperationException(
                $"The migration rewriting {table}.{column} from the wall clock to UTC was added in the zone '{id}', which this "
                + "machine does not know. A container image needs its tzdata package.");
        }

        if (configured is not null && !configured.HasSameRules(zone))
        {
            throw new InvalidOperationException(
                $"The migration rewriting {table}.{column} from the wall clock to UTC was added in the zone '{id}', and the app "
                + $"names '{configured.Id}'. Rewriting in either could be an hour or two off: add the migration again in the "
                + "app's zone, or name the zone the rows were written in.");
        }

        return zone;
    }

    /// <summary>
    ///     <paramref name="operations" />, each rewrite step replaced by the SQL <paramref name="rewrite" /> writes for its
    ///     column — or by nothing, where it writes none.
    /// </summary>
    internal static IReadOnlyList<MigrationOperation> Written(
        IReadOnlyList<MigrationOperation> operations, Func<string, string?, string, TimeZoneInfo, string?> rewrite)
    {
        if (!operations.Any(static o => Of(o) is not null))
        {
            return operations;
        }

        var written = new List<MigrationOperation>(operations.Count);
        foreach (var operation in operations)
        {
            if (Of(operation) is not { } column)
            {
                written.Add(operation);
            }
            else if (rewrite(column.Table, column.Schema, column.Column, ZoneOf(column.Zone, column.Table, column.Column)) is { } sql)
            {
                written.Add(new SqlOperation { Sql = sql });
            }
        }

        return written;
    }

    /// <summary>
    ///     The steps a migration from <paramref name="source" /> to <paramref name="target" /> needs: one for each column of
    ///     a table both have, marked in the target and not in the source. A table or column the migration creates holds no
    ///     row to rewrite, and the first migration has no source.
    /// </summary>
    /// <param name="source">The model the database has, or null for the first migration.</param>
    /// <param name="target">The model the migration moves to.</param>
    /// <param name="operations">
    ///     The migration's other steps: a table or column one of them renames (Rask's <c>fuelings</c> over EF Core's
    ///     <c>Fuelings</c>) is found under its old name in <paramref name="source" />, and rewritten under its new one —
    ///     after the renames, since the step goes last.
    /// </param>
    /// <param name="zone">
    ///     The zone the app NAMES (<c>AmbientClock.NamedZone</c>), fixed into each step; null where it names none, which
    ///     refuses a step rather than fixing in the zone of the machine that happens to add the migration.
    /// </param>
    /// <exception cref="InvalidOperationException">A column is to be rewritten and <paramref name="zone" /> is null.</exception>
    internal static IEnumerable<SqlOperation> Between(
        IRelationalModel? source, IRelationalModel target, IReadOnlyList<MigrationOperation> operations, TimeZoneInfo? zone) =>
        Columns(source, target, operations).Select(c => Rewriting(c.Table, c.Schema, c.Column, zone ?? throw NoZoneNamed(c.Table, c.Column)));

    /// <summary>Whether a migration from <paramref name="source" /> to <paramref name="target" /> owes a rewrite — whatever the zone.</summary>
    internal static bool Owed(IRelationalModel? source, IRelationalModel target) => Columns(source, target, []).Any();

    private static IEnumerable<(string Table, string? Schema, string Column)> Columns(
        IRelationalModel? source, IRelationalModel target, IReadOnlyList<MigrationOperation> operations)
    {
        if (source is null)
        {
            yield break;
        }

        foreach (var table in target.Tables)
        {
            if (SourceSchema.Table(source, table, operations) is not { } before)
            {
                continue;
            }

            foreach (var column in table.Columns.Where(c => Marked(c) && SourceSchema.Column(before, table, c, operations) is { } was && !Marked(was)).Select(static c => c.Name))
            {
                yield return (table.Name, table.Schema, column);
            }
        }
    }

    // Under `dotnet ef` a machine's zone is whatever its TZ says — UTC on a server, in a container, under `TZ=UTC` — so it
    // is never guessed: a step fixed in it would rewrite every row an hour or two off, silently, forever.
    private static InvalidOperationException NoZoneNamed(string table, string column) =>
        new($"The migration rewrites {table}.{column} from the app's wall clock to UTC, and fixes the zone that wall clock "
            + "was kept in into itself — but the app names no time zone, and this machine's own "
            + $"('{TimeZoneInfo.Local.Id}') is not the app's to guess. Name it where the app does: "
            + "builder.Services.AddRask(timeZone: \"Europe/Budapest\") in Program.cs, or c.TimeZone = \"Europe/Budapest\" "
            + "on a RaskApp — as a string constant, which the design-time factory Rask generates for dotnet ef reads from "
            + "the code — then add the migration again. An IDesignTimeDbContextFactory of the app's own names it by "
            + "calling services.AddRask(timeZone: …) itself.");

    /// <summary>[name], a ] in it doubled: a name of any characters, read back as written.</summary>
    internal static string Quoted(string name) => "[" + name.Replace("]", "]]", StringComparison.Ordinal) + "]";

    /// <summary>The names <see cref="Quoted" /> wrote, dot-separated, read back as written.</summary>
    internal static List<string> Unquoted(string text)
    {
        var names = new List<string>();
        var at = 0;
        while (at < text.Length && text[at] == '[')
        {
            var name = new StringBuilder();
            at++;
            while (at < text.Length && (text[at] != ']' || (at + 1 < text.Length && text[at + 1] == ']')))
            {
                at += text[at] == ']' ? 2 : 1;
                name.Append(text[at - 1]);
            }

            names.Add(name.ToString());
            at += 2; // the closing ] and the dot after it
        }

        return names;
    }

    /// <summary>
    ///     Whether <paramref name="property" />'s column holds the UTC instant on a provider that once kept the wall clock:
    ///     marked for its rewrite, or by the app as stored in UTC already (<see cref="StoredInUtc" />).
    /// </summary>
    internal static bool HoldsUtc(IReadOnlyProperty property) => Says(property, Annotation) || Says(property, StoredInUtc);

    private static bool Says(IReadOnlyProperty property, string annotation) => property.FindAnnotation(annotation)?.Value is true;

    private static bool Marked(IColumn column) =>
        column.PropertyMappings.Any(static m => Says(m.Property, Annotation));
}
