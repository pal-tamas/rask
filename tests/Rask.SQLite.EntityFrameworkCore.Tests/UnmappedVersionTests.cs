using Microsoft.EntityFrameworkCore;
using Rask.Data;

namespace Rask.SQLite.EntityFrameworkCore.Tests;

/// <summary>
///     A context of the app's own that maps an aggregate and skips Rask's conventions: its model is refused with the lines
///     that map the aggregate's Version, not with EF Core's "could not be mapped" — and the same context with them builds.
/// </summary>
public sealed class UnmappedVersionTests : IDisposable
{
    private readonly InMemorySqlite _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public void A_context_without_Rask_s_conventions_is_refused_naming_the_aggregate_and_the_lines_to_add()
    {
        using var db = new BareLedgerContext(new DbContextOptionsBuilder<BareLedgerContext>().UseRaskSqliteAt(_database.ConnectionString).Options);

        var refused = Assert.Throws<InvalidOperationException>(() => db.Model);

        Assert.StartsWith("Ledger.Version is the RowVersion every aggregate has", refused.Message, StringComparison.Ordinal);
        Assert.Contains("ModelRegistry.ApplyConventions(configurationBuilder);", refused.Message, StringComparison.Ordinal);
        Assert.Contains("modelBuilder.ApplyRaskConventions(this)", refused.Message, StringComparison.Ordinal);
        Assert.Contains("could not be mapped", refused.InnerException!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_same_context_with_Rask_s_conventions_maps_the_Version_as_an_int_concurrency_token()
    {
        using var db = new LedgerContext(new DbContextOptionsBuilder<LedgerContext>().UseRaskSqliteAt(_database.ConnectionString).Options);

        var version = db.Model.FindEntityType(typeof(Ledger))!.FindProperty(Columns.Version)!;

        Assert.True(version.IsConcurrencyToken);
        Assert.Equal(typeof(int), version.GetTypeMapping().Converter?.ProviderClrType);
    }

    private sealed class BareLedgerContext(DbContextOptions<BareLedgerContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<Ledger>();
    }

    private sealed class LedgerContext(DbContextOptions<LedgerContext> options) : DbContext(options)
    {
        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
            ModelRegistry.ApplyConventions(configurationBuilder);

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Ledger>();
            modelBuilder.ApplyRaskConventions(this);
        }
    }
}

internal sealed class Ledger : Aggregate<int>
{
    public string Name { get; private set; } = string.Empty;
}
