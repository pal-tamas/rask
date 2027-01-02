using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.SQLite.EntityFrameworkCore.Tests;

/// <summary>A pallet as the release before writes it.</summary>
public sealed class PalletBefore
{
    public int Id { get; set; }

    public string? Mark { get; set; }
}

/// <summary>A pallet now: two columns more, both required, and its mark required too, which rebuilds the table.</summary>
public sealed class PalletNow
{
    public int Id { get; set; }

    public string Mark { get; set; } = "";

    public int Tier { get; set; }

    public string Zone { get; set; } = "";
}

/// <summary>The pallets as they were.</summary>
public sealed class PalletBeforeContext(DbContextOptions<PalletBeforeContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<PalletBefore>().ToTable("pallets");
}

/// <summary>The pallets now.</summary>
public sealed class PalletNowContext(DbContextOptions<PalletNowContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<PalletNow>().ToTable("pallets");
}

/// <summary>
///     A required column a migration adds keeps its default when SQLite rebuilds the table for another change in it, so the
///     release before, which writes no such column, still adds its rows.
/// </summary>
public sealed class AddedDefaultRebuildTests : IAsyncLifetime
{
    private readonly SqliteConnection _keeper = new($"Data Source=rask-added-default-{Guid.NewGuid():N};Mode=Memory;Cache=Shared");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await _keeper.OpenAsync(Ct);

    public async ValueTask DisposeAsync()
    {
        await _keeper.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task A_required_column_added_as_its_table_is_rebuilt_keeps_its_default_for_a_row_written_without_it()
    {
        await using var before = new PalletBeforeContext(new DbContextOptionsBuilder<PalletBeforeContext>().UseRaskSqliteAt(_keeper.ConnectionString).Options);
        await using var now = new PalletNowContext(new DbContextOptionsBuilder<PalletNowContext>().UseRaskSqliteAt(_keeper.ConnectionString).Options);
        await before.Database.EnsureCreatedAsync(Ct);
        var model = now.GetService<IDesignTimeModel>().Model;
        var operations = now.GetService<IMigrationsModelDiffer>().GetDifferences(
            before.GetService<IDesignTimeModel>().Model.GetRelationalModel(), model.GetRelationalModel());
        var zone = operations.OfType<AddColumnOperation>().Single(static a => a.Name == "Zone");
        (zone.DefaultValue, zone.DefaultValueSql) = (null, "'A' || '1'");
        operations.OfType<AddColumnOperation>().Single(static a => a.Name == "Tier").DefaultValue = 3;

        var commands = now.GetService<IMigrationsSqlGenerator>().Generate(operations, model);
        await now.GetService<IMigrationCommandExecutor>().ExecuteNonQueryAsync(commands, now.GetService<IRelationalConnection>(), Ct);
        before.Add(new PalletBefore { Mark = "written by the release before" });
        await before.SaveChangesAsync(Ct);
        var pallet = await now.Set<PalletNow>().AsNoTracking().SingleAsync(Ct);

        Assert.Contains(commands, static c => c.CommandText.Contains("ef_temp_pallets", StringComparison.Ordinal));
        Assert.Equal((3, "A1", "written by the release before"), (pallet.Tier, pallet.Zone, pallet.Mark));
    }
}
