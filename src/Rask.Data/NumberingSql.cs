using System.Globalization;
using System.Text;

namespace Rask.Data;

/// <summary>
///     The statement a migration numbers a table with (<see cref="NumberedMigration" />): <c>ROW_NUMBER()</c> over the rows
///     the numbering counts, partitioned by their group and ordered as declared, a part taking its fill's number, every
///     other row none — and only the numbers that changed written. The same on SQL Server, PostgreSQL and SQLite, but for
///     the shape of an <c>UPDATE</c> over a join.
/// </summary>
/// <param name="Table">The table, delimited.</param>
/// <param name="Key">The key's column, delimited.</param>
/// <param name="Number">The numbered column, delimited.</param>
/// <param name="NumberIsNullable">Whether the column holds no number; one that cannot is written 0, as a save writes it.</param>
/// <param name="Groups">The columns a group is told by — the tenant's, then the <c>within</c> — delimited.</param>
/// <param name="Order">The order's columns, the key last, delimited.</param>
/// <param name="Same">The column naming the row whose number a part takes, delimited; null for none.</param>
/// <param name="Counted">The query of the keys the numbering counts.</param>
/// <param name="Seen">The query of the keys a save sees: every row but a soft-deleted one.</param>
internal sealed record NumberingSql(
    string Table,
    string Key,
    string Number,
    bool NumberIsNullable,
    IReadOnlyList<string> Groups,
    IReadOnlyList<string> Order,
    string? Same,
    string Counted,
    string Seen)
{
    private const string Row = "rask_row";
    private const string Target = "rask_target";

    /// <summary>The statement, for the provider <paramref name="provider" /> names (<c>Database.ProviderName</c>).</summary>
    internal string Statement(string? provider)
    {
        var placed = Same is null ? Row + "." + Key : $"COALESCE({Row}.{Same}, {Row}.{Key})";
        var value = NumberIsNullable ? "rask_counted.rask_number" : "COALESCE(rask_counted.rask_number, 0)";
        var changed =
            $"({Target}.{Number} <> rask_numbered.rask_number OR ({Target}.{Number} IS NULL AND rask_numbered.rask_number IS NOT NULL) " +
            $"OR ({Target}.{Number} IS NOT NULL AND rask_numbered.rask_number IS NULL))";

        var sql = new StringBuilder()
            .Append("WITH rask_counted AS (\n")
            .Append(CultureInfo.InvariantCulture, $"    SELECT {Row}.{Key} AS rask_key, ROW_NUMBER() OVER (PARTITION BY {Joined(Groups)} ORDER BY {Joined(Order)}) AS rask_number\n")
            .Append(CultureInfo.InvariantCulture, $"    FROM {Table} AS {Row}\n")
            .Append(CultureInfo.InvariantCulture, $"    WHERE {Row}.{Key} IN ({Counted})\n")
            .Append("),\n")
            .Append("rask_numbered AS (\n")
            .Append(CultureInfo.InvariantCulture, $"    SELECT {Row}.{Key} AS rask_key, {value} AS rask_number\n")
            .Append(CultureInfo.InvariantCulture, $"    FROM {Table} AS {Row}\n")
            .Append(CultureInfo.InvariantCulture, $"    LEFT JOIN rask_counted ON rask_counted.rask_key = {placed}\n")
            .Append(CultureInfo.InvariantCulture, $"    WHERE {Row}.{Key} IN ({Seen})\n")
            .Append(")\n");

        // SQL Server updates the alias of a join; PostgreSQL and SQLite join FROM the table they update.
        return (string.Equals(provider, ProviderNames.SqlServer, StringComparison.Ordinal)
            ? sql.Append(CultureInfo.InvariantCulture, $"UPDATE {Target}\nSET {Number} = rask_numbered.rask_number\n")
                .Append(CultureInfo.InvariantCulture, $"FROM {Table} AS {Target}\nINNER JOIN rask_numbered ON {Target}.{Key} = rask_numbered.rask_key\n")
                .Append(CultureInfo.InvariantCulture, $"WHERE {changed};")
            : sql.Append(CultureInfo.InvariantCulture, $"UPDATE {Table} AS {Target}\nSET {Number} = rask_numbered.rask_number\n")
                .Append(CultureInfo.InvariantCulture, $"FROM rask_numbered\nWHERE {Target}.{Key} = rask_numbered.rask_key AND {changed};")).ToString();
    }

    private static string Joined(IEnumerable<string> columns) => string.Join(", ", columns.Select(static c => Row + "." + c));
}
