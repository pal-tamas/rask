using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace Rask.SqlServer.Tests;

/// <summary>
///     An app's numbered tenants and users moved to Guid keys, as the SQL Server script <c>rask db add</c>'s migration
///     becomes: each column through one of its own, in the stored Guid layout, its keys, indexes and foreign keys made again.
/// </summary>
public sealed class NumbersToGuidsScriptTests
{
    private static readonly IServiceProvider Services = ConfigurationServices.With(
        new Dictionary<string, string?> { ["Rask:ConnectionStrings:App"] = "Server=unused;Database=unused" });

    [Fact]
    public void Each_number_moves_through_a_column_of_its_own_in_the_stored_layout_and_nothing_it_held_is_lost()
    {
        using var before = new BeforeContext(Options<BeforeContext>());
        using var after = new AfterContext(Options<AfterContext>());
        var model = after.GetService<IDesignTimeModel>().Model;

        var operations = after.GetService<IMigrationsModelDiffer>().GetDifferences(Relational(before), model.GetRelationalModel());
        var sql = string.Join("\n", after.GetService<IMigrationsSqlGenerator>().Generate(operations, model).Select(static c => c.CommandText));

        var covering = model.FindEntityType(typeof(AfterSlip))!.GetIndexes().Single(static i => i.GetIncludeProperties() is { Count: > 0 }).GetDatabaseName()!;
        Assert.Contains(operations, static o => o is AlterColumnOperation a && a["Rask:NumberToGuid"] is true);
        Assert.Contains("_rask_guid] uniqueidentifier NULL", sql, StringComparison.Ordinal);
        Assert.Contains("AS binary(8))", sql, StringComparison.Ordinal);
        Assert.Contains("IF EXISTS (SELECT 1 FROM sys.objects WHERE name = ", sql, StringComparison.Ordinal);
        Assert.Contains("DROP INDEX IF EXISTS [" + covering + "]", sql, StringComparison.Ordinal);
        Assert.Contains("uniqueidentifier NOT NULL", sql, StringComparison.Ordinal);
        Assert.Contains("FOREIGN KEY", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("IDENTITY", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void A_move_with_no_model_to_make_its_keys_from_is_refused_by_name()
    {
        using var before = new BeforeContext(Options<BeforeContext>());
        using var after = new AfterContext(Options<AfterContext>());
        var operations = after.GetService<IMigrationsModelDiffer>()
            .GetDifferences(Relational(before), after.GetService<IDesignTimeModel>().Model.GetRelationalModel());

        var refused = Record.Exception(() => after.GetService<IMigrationsSqlGenerator>().Generate(operations, model: null));

        Assert.Contains("rask db add", Assert.IsType<InvalidOperationException>(refused).Message, StringComparison.Ordinal);
    }

    private static DbContextOptions<TContext> Options<TContext>()
        where TContext : DbContext =>
        new DbContextOptionsBuilder<TContext>().UseRaskSqlServer(Services).Options;

    private static IRelationalModel Relational(DbContext context) => context.GetService<IDesignTimeModel>().Model.GetRelationalModel();

    private sealed class BeforeShop
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";
    }

    private sealed class BeforeSlip
    {
        public int Id { get; set; }

        public string Text { get; set; } = "";

        public int ShopId { get; set; }

        public int? ReviewerId { get; set; }
    }

    private sealed class AfterShop
    {
        public Guid Id { get; set; }

        public string Name { get; set; } = "";
    }

    private sealed class AfterSlip
    {
        public int Id { get; set; }

        public string Text { get; set; } = "";

        public Guid ShopId { get; set; }

        public Guid? ReviewerId { get; set; }
    }

    private sealed class BeforeContext(DbContextOptions<BeforeContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<BeforeShop>(b => b.ToTable("Shops"));
            modelBuilder.Entity<BeforeSlip>(b =>
            {
                b.ToTable("Slips");
                b.HasOne<BeforeShop>().WithMany().HasForeignKey(s => s.ShopId);
                b.HasIndex(s => s.Text).IncludeProperties(s => s.ReviewerId);
            });
        }
    }

    private sealed class AfterContext(DbContextOptions<AfterContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<AfterShop>(b =>
            {
                b.ToTable("Shops");
                b.Property(s => s.Id).ValueGeneratedNever();
            });
            modelBuilder.Entity<AfterSlip>(b =>
            {
                b.ToTable("Slips");
                b.HasOne<AfterShop>().WithMany().HasForeignKey(s => s.ShopId);
                b.HasOne<AfterShop>().WithMany().HasForeignKey(s => s.ReviewerId);
                b.HasIndex(s => s.Text).IncludeProperties(s => s.ReviewerId);
            });
        }
    }
}
