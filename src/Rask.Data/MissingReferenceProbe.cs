using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Data;

/// <summary>
///     Asks the database which of the keys a refused insert or update set point at no row — for a save whose error does
///     not say which (SQLite names no constraint), or names a constraint more than one row of the save holds.
/// </summary>
/// <remarks>
///     ONE statement, on the connection and in the transaction the save ran in, asked only after the database refused
///     it: <c>SELECT 0 WHERE NOT EXISTS (…) UNION ALL SELECT 1 WHERE NOT EXISTS (…)</c>, one <c>NOT EXISTS</c> per
///     reference over the referenced table's key. No filter of the model's is in it: the database's foreign key asks
///     the bare table, and so does this. Identifiers are the model's, quoted by the provider; every value is a parameter.
///     A save PostgreSQL refused inside a transaction has been rolled back to EF Core's savepoint by then, so the
///     transaction can still be asked.
/// </remarks>
internal static class MissingReferenceProbe
{
    // Far under SQLite's 32,766 host parameters; a save that set more keys than this is answered without asking.
    private const int MostValues = 10_000;

    /// <summary>The places in <paramref name="references" /> whose values name no row; null when it could not ask.</summary>
    internal static HashSet<int>? Missing(DbContext context, IReadOnlyList<(IForeignKey Key, object?[] Values)> references)
    {
        if (references.Count == 0 || references.Sum(static r => r.Values.Length) > MostValues ||
            references.Any(static r => ReferenceProbe.StoreOf(r.Key.PrincipalKey.DeclaringEntityType) is null))
        {
            return null;
        }

        var sql = context.GetService<ISqlGenerationHelper>();
        var connection = context.Database.GetDbConnection();
        var opened = connection.State != ConnectionState.Open;

        using var command = connection.CreateCommand();
        command.Transaction = context.Database.CurrentTransaction?.GetDbTransaction();

#pragma warning disable CA2100 // identifiers are the model's, quoted by the provider; every value is a parameter
        command.CommandText = Text(sql, command, references);
#pragma warning restore CA2100

        try
        {
            if (opened)
            {
                connection.Open();
            }

            var missing = new HashSet<int>();
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                missing.Add(Convert.ToInt32(reader.GetValue(0), CultureInfo.InvariantCulture));
            }

            return missing;
        }
        finally
        {
            if (opened)
            {
                connection.Close();
            }
        }
    }

    // SELECT 0 WHERE NOT EXISTS (SELECT 1 FROM "kilns" WHERE "id" = @rask_missing_0) UNION ALL SELECT 1 …
    private static string Text(ISqlGenerationHelper sql, DbCommand command, IReadOnlyList<(IForeignKey Key, object?[] Values)> references)
    {
        var text = new StringBuilder();
        for (var i = 0; i < references.Count; i++)
        {
            var (key, values) = references[i];
            var principal = key.PrincipalKey.DeclaringEntityType;
            var store = ReferenceProbe.StoreOf(principal)!.Value;

            text.Append(i == 0 ? "" : " UNION ALL ")
                .Append(CultureInfo.InvariantCulture, $"SELECT {i} WHERE NOT EXISTS (SELECT 1 FROM {ReferenceProbe.Table(sql, principal)} WHERE ");

            for (var j = 0; j < values.Length; j++)
            {
                var name = string.Create(CultureInfo.InvariantCulture, $"rask_missing_{command.Parameters.Count}");
                command.Parameters.Add(key.Properties[j].GetRelationalTypeMapping().CreateParameter(command, name, values[j], nullable: false));
                text.Append(j == 0 ? "" : " AND ")
                    .Append(ReferenceProbe.Columns(sql, [key.PrincipalKey.Properties[j]], store, qualifier: null))
                    .Append(" = ").Append(sql.GenerateParameterNamePlaceholder(name));
            }

            text.Append(')');
        }

        return text.ToString();
    }
}
