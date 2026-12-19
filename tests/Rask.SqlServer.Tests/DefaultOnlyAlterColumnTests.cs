using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.Configuration;

namespace Rask.SqlServer.Tests;

/// <summary>
///     The SQL SqlServer writes for an <c>AlterColumn</c> that changes only the column's default, read without a server: the
///     default constraint alone, never an <c>ALTER COLUMN</c>, which SQL Server refuses for a column a filtered index reads
///     (TA, 2026-12-19: <c>Transaction.state</c> under <c>Transaction_moved_tank_idx</c>). The run against a server, with the
///     filtered index there, is Rask.Providers.E2E.Tests' DefaultOnlyAlterColumnTests.
/// </summary>
public sealed class DefaultOnlyAlterColumnTests
{
    private static readonly IServiceProvider Services = new ConfigurationServices(
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Rask:ConnectionStrings:App"] = "Server=unused;Database=unused" }).Build());

    [Fact]
    public void A_named_default_dropped_drops_its_constraint_and_leaves_the_column_alone()
    {
        using var db = Open();
        var builder = new MigrationBuilder(db.Database.ProviderName);
        builder.AlterColumn<int>(
                name: "state", schema: "dbo", table: "Transaction", type: "int", nullable: false,
                oldClrType: typeof(int), oldType: "int", oldDefaultValueSql: "0")
            .OldAnnotation(RelationalAnnotationNames.DefaultConstraintName, "Transaction_state_df");

        var sql = Generate(db, builder.Operations);

        Assert.Contains("ALTER TABLE [dbo].[Transaction] DROP CONSTRAINT [Transaction_state_df];", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("ALTER COLUMN", sql, StringComparison.Ordinal);
        Assert.DoesNotContain(" ADD", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void A_default_changed_drops_the_old_constraint_and_adds_the_new_one()
    {
        using var db = Open();
        var builder = new MigrationBuilder(db.Database.ProviderName);
        builder.AlterColumn<int>(
                name: "state", schema: "dbo", table: "Transaction", type: "int", nullable: false, defaultValue: 2,
                oldClrType: typeof(int), oldType: "int", oldDefaultValueSql: "0")
            .Annotation(RelationalAnnotationNames.DefaultConstraintName, "Transaction_state_df")
            .OldAnnotation(RelationalAnnotationNames.DefaultConstraintName, "Transaction_state_df");

        var sql = Generate(db, builder.Operations);

        Assert.Contains("ALTER TABLE [dbo].[Transaction] DROP CONSTRAINT [Transaction_state_df];", sql, StringComparison.Ordinal);
        Assert.Contains("ALTER TABLE [dbo].[Transaction] ADD CONSTRAINT [Transaction_state_df] DEFAULT 2 FOR [state];", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("ALTER COLUMN", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void A_default_added_to_a_column_with_none_adds_it_alone()
    {
        using var db = Open();
        var builder = new MigrationBuilder(db.Database.ProviderName);
        builder.AlterColumn<int>(
            name: "state", schema: "dbo", table: "Transaction", type: "int", nullable: false, defaultValueSql: "1",
            oldClrType: typeof(int), oldType: "int");

        var sql = Generate(db, builder.Operations);

        Assert.Contains("ALTER TABLE [dbo].[Transaction] ADD DEFAULT (1) FOR [state];", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("ALTER COLUMN", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void A_column_whose_nullability_changes_beside_its_default_is_altered_as_ef_core_alters_it()
    {
        using var db = Open();
        var builder = new MigrationBuilder(db.Database.ProviderName);
        builder.AlterColumn<int>(
                name: "state", schema: "dbo", table: "Transaction", type: "int", nullable: true,
                oldClrType: typeof(int), oldType: "int", oldDefaultValueSql: "0")
            .OldAnnotation(RelationalAnnotationNames.DefaultConstraintName, "Transaction_state_df");

        var sql = Generate(db, builder.Operations);

        Assert.Contains("ALTER TABLE [dbo].[Transaction] ALTER COLUMN [state] int NULL;", sql, StringComparison.Ordinal);
    }

    private static string Generate(DbContext db, IReadOnlyList<MigrationOperation> operations) =>
        string.Concat(db.GetService<IMigrationsSqlGenerator>().Generate(operations, db.Model).Select(static c => c.CommandText));

    private static EmptyContext Open() => new(new DbContextOptionsBuilder<EmptyContext>().UseRaskSqlServer(Services).Options);

    private sealed class EmptyContext(DbContextOptions<EmptyContext> options) : DbContext(options);

    // Just the configuration: that is all the provider asks for.
    private sealed class ConfigurationServices(IConfiguration configuration) : IServiceProvider
    {
        public object? GetService(Type serviceType) => serviceType == typeof(IConfiguration) ? configuration : null;
    }
}
