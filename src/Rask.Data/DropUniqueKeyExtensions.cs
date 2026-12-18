using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Migrations.Operations.Builders;

namespace Rask.Data;

/// <summary>A unique key dropped by name, whichever form the database holds it in: <c>b.DropUniqueKey("ix_tanks_name", "tanks")</c>.</summary>
/// <remarks>
///     A database made before a model moved its unique keys to indexes still holds them as <c>UNIQUE</c> constraints (the
///     name the index has now), while one made since holds the indexes: EF Core's <c>DropIndex</c> fails on the first and
///     <c>DropUniqueConstraint</c> on the second. Each Rask provider writes the check: SQL Server drops the constraint when
///     <c>OBJECT_ID(…, 'UQ')</c> finds it, else the index when <c>sys.indexes</c> has it; PostgreSQL drops
///     <c>CONSTRAINT IF EXISTS</c>, then <c>INDEX IF EXISTS</c>; SQLite, whose unique keys a migration makes are always
///     indexes (a constraint in a table's definition goes only with the table), drops <c>INDEX IF EXISTS</c>. A key the
///     table holds in neither form is no error.
/// </remarks>
public static class DropUniqueKeyExtensions
{
    /// <summary>The annotation on the <see cref="DropIndexOperation" /> that asks for either form, and for none.</summary>
    internal const string EitherForm = "Rask:DropUniqueKey";

    /// <summary>
    ///     Drops the unique key <paramref name="name" /> on <paramref name="table" />, a constraint or an index, whichever
    ///     the database holds, and does nothing when it holds neither.
    /// </summary>
    /// <param name="migrationBuilder">The migration's builder.</param>
    /// <param name="name">The constraint's or the index's name.</param>
    /// <param name="table">The table it is on.</param>
    /// <param name="schema">The table's schema, or null for the default one.</param>
    /// <returns>A builder for the operation: a <see cref="DropIndexOperation" /> marked to take either form.</returns>
    public static OperationBuilder<DropIndexOperation> DropUniqueKey(
        this MigrationBuilder migrationBuilder, string name, string table, string? schema = null)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(table);

        var operation = new DropIndexOperation { Name = name, Table = table, Schema = schema };
        operation.AddAnnotation(EitherForm, true);
        migrationBuilder.Operations.Add(operation);
        return new OperationBuilder<DropIndexOperation>(operation);
    }
}
