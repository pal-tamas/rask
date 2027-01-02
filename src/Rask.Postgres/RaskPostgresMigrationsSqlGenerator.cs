// EF1001: NpgsqlMigrationsSqlGenerator's constructor takes Npgsql's singleton options from an Internal namespace. Deriving
// from the provider's generator is the only seam that adds DDL to a migration while keeping everything Npgsql emits.
#pragma warning disable EF1001

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure.Internal;
using Npgsql.EntityFrameworkCore.PostgreSQL.Migrations;
using Rask.Data;

namespace Rask.Postgres;

/// <summary>
/// Npgsql's migrations, plus the objects no model annotation describes: the <c>rask_unicode</c> text search
/// configuration PostgreSQL full-text search needs (#1109), and the <c>rask_text</c> collation the app's language asks for
/// (<see cref="PostgresTextCollation" />), and the <c>rask_search</c> collation <c>x.Loosely()</c> compares by
/// (<see cref="PostgresSearchCollation" />).
/// </summary>
/// <remarks>
/// The column and its GIN index are Npgsql's own (see <see cref="PostgresFullTextSearchConvention" />). What is added
/// here runs first in any migration that creates or changes a table searching with <see cref="FullTextTokenizer.Unicode" />,
/// and is idempotent, so a later migration running it again changes nothing.
/// </remarks>
internal sealed class RaskPostgresMigrationsSqlGenerator(
    MigrationsSqlGeneratorDependencies dependencies,
    INpgsqlSingletonOptions npgsqlOptions,
    IQuerySqlGeneratorFactory querySqlGeneratorFactory)
    : NpgsqlMigrationsSqlGenerator(dependencies, npgsqlOptions, querySqlGeneratorFactory), IFullTextSearchEnforcer
{
    // Npgsql's annotation of an index created with CREATE INDEX CONCURRENTLY.
    private const string CreatedConcurrently = "Npgsql:CreatedConcurrently";

    public override IReadOnlyList<MigrationCommand> Generate(
        IReadOnlyList<MigrationOperation> operations,
        IModel? model = null,
        MigrationsSqlGenerationOptions options = MigrationsSqlGenerationOptions.Default)
    {
        var commands = base.Generate(
            NumberedMigration.Written(NumbersToGuids.Moved(operations, model, ProviderNames.Postgres, Dependencies.SqlGenerationHelper), Dependencies.CurrentContext.Context),
            model,
            options);
        var collation = PostgresTextCollation.CreateFor(operations, model);
        var unicode = model is not null && NeedsUnicodeConfiguration(operations, model);
        var search = PostgresSearchCollation.CreatedBy(operations);
        if (collation is null && !unicode && !search)
        {
            return commands;
        }

        var builder = new MigrationCommandListBuilder(Dependencies);
        if (search)
        {
            builder.AppendLine(PostgresSearchCollation.Create);
            builder.EndCommand();
        }

        if (collation is not null)
        {
            builder.AppendLines(collation);
            builder.EndCommand();
        }

        if (unicode)
        {
            builder.AppendLines(PostgresFullTextSearch.CreateUnicodeConfiguration);
            builder.EndCommand();
        }

        return [.. builder.GetCommandList(), .. commands];
    }

    /// <summary>
    ///     A key Rask's conventions own (<see cref="IfMissing" />) is added only when its table has no constraint of its
    ///     name, and a <c>RAISE NOTICE</c> says so when it has.
    /// </summary>
    protected override void Generate(AddForeignKeyOperation operation, IModel? model, MigrationCommandListBuilder builder, bool terminate = true)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(builder);
        if (!IfMissing.IsMarked(operation))
        {
            base.Generate(operation, model, builder, terminate);
            return;
        }

        var sql = Dependencies.SqlGenerationHelper;
        Guard(builder, $"NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = {Text(operation.Name)} AND conrelid = to_regclass({Text(sql.DelimitIdentifier(operation.Table, operation.Schema))}))");
        using (builder.Indent())
        {
            base.Generate(operation, model, builder, terminate: false);
            builder.AppendLine(sql.StatementTerminator);
        }

        Kept(builder, IfMissing.Kept("foreign key", operation.Name, operation.Table, operation.Schema), terminate);
    }

    /// <summary>
    ///     An index Rask's conventions own (<see cref="IfMissing" />) is created only when its schema has no relation of its
    ///     name, and a <c>RAISE NOTICE</c> says so when it has. One created concurrently cannot run in a <c>DO</c> block,
    ///     and is written as Npgsql writes it.
    /// </summary>
    protected override void Generate(CreateIndexOperation operation, IModel? model, MigrationCommandListBuilder builder, bool terminate = true)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(builder);
        if (!IfMissing.IsMarked(operation) || operation[CreatedConcurrently] is true)
        {
            base.Generate(operation, model, builder, terminate);
            return;
        }

        var sql = Dependencies.SqlGenerationHelper;
        Guard(builder, $"to_regclass({Text(sql.DelimitIdentifier(operation.Name, operation.Schema))}) IS NULL");
        using (builder.Indent())
        {
            base.Generate(operation, model, builder, terminate: false);
            builder.AppendLine(sql.StatementTerminator);
        }

        Kept(builder, IfMissing.Kept("index", operation.Name, operation.Table, operation.Schema), terminate);
    }

    // The DO block's start, up to the THEN its add follows.
    /// <summary>A unique key dropped by name: the constraint when the table holds one, then the index when it holds that.</summary>
    protected override void Generate(DropIndexOperation operation, IModel? model, MigrationCommandListBuilder builder, bool terminate = true)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(builder);
        // `b.DropUniqueKey(…)` (Rask.Data): the constraint or the index of that name, whichever the table holds.
        if (operation.FindAnnotation("Rask:DropUniqueKey") is null || operation.Table is null)
        {
            base.Generate(operation, model, builder, terminate);
            return;
        }

        var drop = operation;
        var sql = Dependencies.SqlGenerationHelper;
        builder
            .Append("ALTER TABLE ").Append(sql.DelimitIdentifier(drop.Table, drop.Schema))
            .Append(" DROP CONSTRAINT IF EXISTS ").Append(sql.DelimitIdentifier(drop.Name)).AppendLine(sql.StatementTerminator)
            .Append("DROP INDEX IF EXISTS ").Append(sql.DelimitIdentifier(drop.Name, drop.Schema)).AppendLine(sql.StatementTerminator);
        if (terminate)
        {
            builder.EndCommand();
        }
    }

    private static void Guard(MigrationCommandListBuilder builder, string condition)
    {
        builder.AppendLine("DO $rask$").AppendLine("BEGIN");
        using (builder.Indent())
        {
            builder.Append("IF ").Append(condition).AppendLine(" THEN");
        }
    }

    // The ELSE that notes the object the database had already, and the DO block's end.
    private void Kept(MigrationCommandListBuilder builder, string kept, bool terminate)
    {
        using (builder.Indent())
        {
            builder.AppendLine("ELSE");
            using (builder.Indent())
            {
                // RAISE reads % in its message as a placeholder.
                builder.Append("RAISE NOTICE ").Append(Text(kept.Replace("%", "%%", StringComparison.Ordinal))).AppendLine(";");
            }

            builder.AppendLine("END IF;");
        }

        builder.Append("END $rask$");
        if (terminate)
        {
            builder.AppendLine(Dependencies.SqlGenerationHelper.StatementTerminator);
            EndStatement(builder);
        }
    }

    private string Text(string value) => Dependencies.TypeMappingSource.GetMapping(typeof(string)).GenerateSqlLiteral(value);

    private static bool NeedsUnicodeConfiguration(IReadOnlyList<MigrationOperation> operations, IModel model)
    {
        var tables = model.GetEntityTypes()
            .Where(e => FullTextSearchSpec.TryParse(e.FindAnnotation(FullTextSearchSpec.AnnotationName)?.Value, out var spec)
                        && spec.Tokenizer == FullTextTokenizer.Unicode)
            .Select(e => e.GetTableName())
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);

        return tables.Count > 0 && operations.Any(o => o switch
        {
            CreateTableOperation create => tables.Contains(create.Name),
            AddColumnOperation add => tables.Contains(add.Table),
            AlterColumnOperation alter => tables.Contains(alter.Table),
            _ => false,
        });
    }
}
