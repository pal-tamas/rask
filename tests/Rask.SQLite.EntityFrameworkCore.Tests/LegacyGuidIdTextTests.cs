using Microsoft.EntityFrameworkCore;
using Rask.Data;
using Rask.Values;

namespace Rask.SQLite.EntityFrameworkCore.Tests;

public readonly partial record struct BinId(Guid Value);

internal sealed class Bin : Aggregate<BinId>
{
    public string Label { get; private set; } = "";
}

/// <summary>A typed Guid id on SQLite, in a Hungarian app.</summary>
internal sealed class BinContext(DbContextOptions options) : DbContext(options)
{
    public DbSet<Bin> Bins => Set<Bin>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Bin>();
        modelBuilder.ApplyRaskConventions();
    }
}

// A Guid id is written lower case on SQLite now, and a key compares byte for byte, as on every other database — even in
// an app whose text compares case aside. A row an older build (or another tool) wrote in upper case is not found by its
// id until the next migration lowers the column (SqliteGuidTextTests).
public sealed class LegacyGuidIdTextTests : IAsyncLifetime
{
    private static readonly Guid Legacy = Guid.Parse("3e18ad13-d95e-4808-97bd-918b457c006b");

    private readonly InMemorySqlite _database = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => _database.DisposeAsync();

    [Fact]
    public async Task An_upper_case_legacy_id_is_not_matched_however_the_app_s_text_compares()
    {
        await using var context = await SeededAsync();

        var found = await context.Bins.CountAsync(b => b.Id == new BinId(Legacy), Cancellation);
        var loaded = await context.Bins.Select(b => b.Id).SingleAsync(Cancellation);

        Assert.Equal(0, found);
        Assert.Equal(new BinId(Legacy), loaded);
    }

    // The table as the context creates it, holding one row whose id was written in upper case.
    private async Task<BinContext> SeededAsync()
    {
        var context = new BinContext(new DbContextOptionsBuilder<BinContext>()
            .UseRaskSqliteAt(_database.ConnectionString, culture: Culture.Hu).Options);
        await context.Database.EnsureCreatedAsync(Cancellation);
        var table = context.Model.FindEntityType(typeof(Bin))!.GetTableName();
#pragma warning disable EF1002 // the table name is the model's own, not input
        await context.Database.ExecuteSqlRawAsync(
            $"INSERT INTO \"{table}\" (\"Id\", \"Label\", \"Version\") VALUES ('{Legacy.ToString().ToUpperInvariant()}', 'legacy', 1)",
            Cancellation);
#pragma warning restore EF1002
        return context;
    }
}
