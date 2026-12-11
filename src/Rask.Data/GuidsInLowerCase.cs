using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Data;

/// <summary>
///     The one-time rewrite of a SQLite database's <see cref="Guid" /> columns, written in EF Core's upper case until Rask
///     kept every <see cref="Guid" /> as lower-case text (<c>LowerGuidTypeMapping</c>): the step
///     <c>RaskMigrationsModelDiffer</c> adds to the first migration after the change, for every column the model now marks
///     <see cref="Annotation" /> and the snapshot did not.
/// </summary>
/// <remarks>
///     <para>
///         One <see cref="SqlOperation" />: <c>UPDATE t SET c = lower(c) WHERE c &lt;&gt; lower(c)</c> for each column, so
///         a row already in lower case (a typed id's) is not written again, with the foreign keys deferred to the
///         migration's commit — a key and the columns that refer to it are lowered one after the other. It is exclusive
///         (<see cref="ExclusiveMigrations" />): an older release beside it would go on writing upper case.
///     </para>
///     <para>
///         A table or column the migration creates holds no row to lower, and the first migration has no source; a table
///         or column it renames is found under its old name in the source and lowered under its new one. SQLite only: SQL
///         Server's <c>uniqueidentifier</c> and PostgreSQL's <c>uuid</c> are binary, and no model of theirs is marked.
///     </para>
/// </remarks>
internal static class GuidsInLowerCase
{
    /// <summary>
    ///     The property annotation that says the column keeps its <see cref="Guid" /> as lower-case text
    ///     (<c>SqliteGuidTextConvention</c>); the migration snapshot keeps it.
    /// </summary>
    internal const string Annotation = "Rask:GuidLowerText";

    /// <summary>The first line of the rewrite.</summary>
    internal const string Marker =
        ExclusiveMigrations.Prefix + ": every Guid column is rewritten to lower-case text, the one form Rask keeps a Guid in on SQLite";

    /// <summary>
    ///     The rewrite a migration from <paramref name="source" /> to <paramref name="target" /> needs, or null when no
    ///     column of a table both have turns marked.
    /// </summary>
    /// <param name="source">The model the database has, or null for the first migration.</param>
    /// <param name="target">The model the migration moves to.</param>
    /// <param name="operations">The migration's other steps, whose renames the rewrite follows.</param>
    /// <param name="sql">The provider's identifier quoting.</param>
    internal static SqlOperation? Between(
        IRelationalModel? source, IRelationalModel target, IReadOnlyList<MigrationOperation> operations, ISqlGenerationHelper sql)
    {
        if (source is null)
        {
            return null;
        }

        var updates = new StringBuilder();
        foreach (var table in target.Tables
                     .Where(static t => !t.IsExcludedFromMigrations)
                     .OrderBy(static t => t.Schema, StringComparer.Ordinal)
                     .ThenBy(static t => t.Name, StringComparer.Ordinal))
        {
            if (SourceSchema.Table(source, table, operations) is not { } before)
            {
                continue;
            }

            foreach (var column in table.Columns.Where(c => c.ComputedColumnSql is null && Marks(c)
                         && SourceSchema.Column(before, table, c, operations) is { } was && !Marks(was)
                         && !HeldNumbers(was)))
            {
                var name = sql.DelimitIdentifier(column.Name);
                updates.Append("UPDATE ").Append(sql.DelimitIdentifier(table.Name, table.Schema))
                    .Append(" SET ").Append(name).Append(" = lower(").Append(name).Append(')')
                    .Append(" WHERE ").Append(name).Append(" <> lower(").Append(name).AppendLine(");");
            }
        }

        return updates.Length == 0
            ? null
            : new SqlOperation
            {
                Sql = new StringBuilder().AppendLine(Marker).AppendLine("PRAGMA defer_foreign_keys = ON;").Append(updates).ToString(),
            };
    }

    // A column that held an app's numbers is written as lower-case Guids by its move (NumbersToGuids), not lowered here.
    private static bool HeldNumbers(IColumn column) =>
        column.ProviderClrType == typeof(int) || column.ProviderClrType == typeof(long) || column.ProviderClrType == typeof(short);

    /// <summary>Whether <paramref name="column" /> keeps its <see cref="Guid" /> as lower-case text.</summary>
    internal static bool Marks(IColumn column) =>
        column.PropertyMappings.Any(static m => m.Property.FindAnnotation(Annotation)?.Value is true);
}
