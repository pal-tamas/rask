using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace Rask.Data;

/// <summary>
///     A <c>b.Numbered(…)</c> numbering newly declared on a table that has rows, or whose rules changed — <c>within</c>,
///     <c>by</c>, <c>skip</c>, <c>Same</c>, <c>SkipWhen</c> — numbered whole, once, by the migration that brings it: the
///     step <c>RaskMigrationsModelDiffer</c> adds for every numbered column whose rules the snapshot does not hold yet.
/// </summary>
/// <remarks>
///     <para>
///         The numbered property carries its rules as <see cref="Annotation" />, which the migration snapshot keeps. A
///         migration from a snapshot whose rules differ — none, for a numbering new to the table or a snapshot older than
///         the annotation — gets one <see cref="SqlOperation" /> for the column, whose SQL is a comment naming it, as
///         <c>rask db add</c> writes it (<c>migrationBuilder.Sql("-- rask:exclusive — Rask: …")</c>). A table the migration
///         creates holds no row to number, and the first migration has no source.
///     </para>
///     <para>
///         Each provider's Rask migration SQL generator turns the step into one set-based <c>UPDATE</c> as the migration
///         applies (<see cref="Written" />), in its transaction: every row of the table numbered by the rules the app
///         declares — <c>ROW_NUMBER()</c> within each group in the declared order, a skipped row and one in no group none,
///         a part its fill's number — and only the numbers that changed written. The SQL comes from Rask.Data, which knows
///         the rules, through <see cref="AppContext" /> (<see cref="SqlSource" />): this file is compiled into Rask.SqlServer
///         too, which does not reference it. The step is exclusive (<see cref="ExclusiveMigrations" />): an older version
///         beside it would go on numbering by the rules it had.
///     </para>
/// </remarks>
internal static class NumberedMigration
{
    /// <summary>The property annotation that holds a numbering's rules, as the snapshot keeps them.</summary>
    internal const string Annotation = "Rask:Numbered";

    /// <summary>
    ///     The <see cref="AppContext" /> data Rask.Data sets once a numbering is declared: a
    ///     <c>Func&lt;DbContext, string, string?, string, string?&gt;</c> answering the SQL that numbers a table's column,
    ///     or null when the context declares no numbering of it.
    /// </summary>
    internal const string SqlSource = "Rask:NumberedSql";

    private const string Prefix = ExclusiveMigrations.Prefix + " — Rask: this numbering's rows are numbered anew as the migration applies: ";

    /// <summary>The step that numbers one column, as it sits in a migration.</summary>
    internal static SqlOperation Numbering(string table, string? schema, string column) =>
        new() { Sql = Prefix + MomentsInUtc.Quoted(schema ?? "") + "." + MomentsInUtc.Quoted(table) + "." + MomentsInUtc.Quoted(column) };

    /// <summary>The column <paramref name="operation" /> numbers, or null for any other operation.</summary>
    internal static (string Table, string? Schema, string Column)? Of(MigrationOperation operation)
    {
        if (operation is not SqlOperation { Sql: { } sql } || !sql.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return null;
        }

        if (MomentsInUtc.Unquoted(sql[Prefix.Length..]) is not [var schema, var table, var column])
        {
            return null;
        }

        return (table, schema.Length == 0 ? null : schema, column);
    }

    /// <summary>
    ///     The steps a migration from <paramref name="source" /> to <paramref name="target" /> needs: one for each numbered
    ///     column of a table both have whose rules the source does not hold.
    /// </summary>
    /// <param name="source">The model the database has, or null for the first migration.</param>
    /// <param name="target">The model the migration moves to.</param>
    /// <param name="operations">The migration's other steps: a table or column one renames is found under its old name.</param>
    internal static IEnumerable<SqlOperation> Between(
        IRelationalModel? source, IRelationalModel target, IReadOnlyList<MigrationOperation> operations) =>
        Columns(source, target, operations).Select(static c => Numbering(c.Table, c.Schema, c.Column));

    /// <summary>Whether a migration from <paramref name="source" /> to <paramref name="target" /> owes a numbering.</summary>
    internal static bool Owed(IRelationalModel? source, IRelationalModel target) => Columns(source, target, []).Any();

    /// <summary>
    ///     <paramref name="operations" />, each numbering step replaced by the SQL that numbers its column in
    ///     <paramref name="context" />'s database — or by nothing, where the context declares no numbering of it any more.
    /// </summary>
    /// <param name="operations">The migration's operations.</param>
    /// <param name="context">The context being migrated, whose model declares the numberings.</param>
    internal static IReadOnlyList<MigrationOperation> Written(IReadOnlyList<MigrationOperation> operations, DbContext context)
    {
        if (!operations.Any(static o => Of(o) is not null))
        {
            return operations;
        }

        var sqlOf = AppContext.GetData(SqlSource) as Func<DbContext, string, string?, string, string?>;
        var written = new List<MigrationOperation>(operations.Count);
        foreach (var operation in operations)
        {
            if (Of(operation) is not { } column)
            {
                written.Add(operation);
            }
            else if (sqlOf?.Invoke(context, column.Table, column.Schema, column.Column) is { } sql)
            {
                written.Add(new SqlOperation { Sql = sql });
            }
        }

        return written;
    }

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

            foreach (var column in table.Columns)
            {
                if (Rules(column) is { } rules &&
                    !string.Equals(SourceSchema.Column(before, table, column, operations) is { } was ? Rules(was) : null, rules, StringComparison.Ordinal))
                {
                    yield return (table.Name, table.Schema, column.Name);
                }
            }
        }
    }

    private static string? Rules(IColumn column) =>
        column.PropertyMappings.Select(static m => m.Property.FindAnnotation(Annotation)?.Value as string).FirstOrDefault(static r => r is not null);
}
