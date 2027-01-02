using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data.Tests;

/// <summary>A catalogue an app seeds with <c>HasData</c>: anonymous rows, since its setters are private.</summary>
public sealed class SeededPackageType : Aggregate<int>
{
    private SeededPackageType() { }

    public string Name { get; private set; } = "";
}

/// <summary>Seeds the catalogue as an app does: one row naming no Version, one naming its own.</summary>
public sealed class SeededContext(DbContextOptions<SeededContext> options) : RaskDbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SeededPackageType>();
        modelBuilder.Entity<Depot>();
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<SeededPackageType>().HasData(
            new { Id = 1, Name = "Box" },
            new { Id = 2, Name = "Tube", Version = new RowVersion(4) });
    }
}

/// <summary>A HasData seed on an aggregate: a row that names no Version starts at the first, as a new row does.</summary>
public sealed class SeedVersionTests
{
    [Fact]
    public async Task A_seed_that_names_no_version_is_stored_at_the_first_and_one_that_names_it_as_it_says()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var context = new SeededContext(Options(connection));

        await context.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);

        var rows = await context.Set<SeededPackageType>().AsNoTracking().OrderBy(t => t.Id).ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(["Box", "Tube"], rows.Select(r => r.Name));
        Assert.Equal([new RowVersion(1), new RowVersion(4)], rows.Select(r => r.Version));
    }

    [Fact]
    public void Only_the_seeded_table_s_version_gets_a_default_and_no_other_schema_changes()
    {
        using var context = new SeededContext(OptionsLayout.LikeAddDbContext<SeededContext>().UseSqlite("Data Source=:memory:").Options);

        var model = context.GetService<IDesignTimeModel>().Model;

        Assert.Equal("1", model.FindEntityType(typeof(SeededPackageType))!.FindProperty(Columns.Version)!.GetDefaultValueSql());
        Assert.Null(model.FindEntityType(typeof(Depot))!.FindProperty(Columns.Version)!.GetDefaultValueSql());
    }

    private static DbContextOptions<SeededContext> Options(SqliteConnection connection) =>
        OptionsLayout.LikeAddDbContext<SeededContext>().UseSqlite(connection).Options;
}
