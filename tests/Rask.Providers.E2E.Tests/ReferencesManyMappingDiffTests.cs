using Microsoft.EntityFrameworkCore;
using Rask.Data.Tests.Shapes;
using Rask.Data.Tests.Shapes.HandLinked;
using Rask.Data.Tests.Shapes.Linked;

namespace Rask.Providers.E2E.Tests;

/// <summary>
///     The no-migration condition for moving a hand-written link child — <c>HasMany&lt;X&gt;</c> of
///     <c>Entity&lt;(Owner, Target)&gt;</c> with <c>.OnDelete(DeleteBehavior.Restrict)</c> to the target — to a
///     <c>ReferencesMany</c> over the same table, on every provider: two sets of one target, a table and an owner column
///     renamed, and a hand-written <c>HasData</c> against a <c>Seed</c>.
/// </summary>
/// <remarks>Proved without a server — a model needs a provider but no connection.</remarks>
public sealed class ReferencesManyMappingDiffTests
{
    private const string OfflineSqlServer = "Server=(local);Database=rask_model_only;Trusted_Connection=True";
    private const string OfflinePostgres = "Host=localhost;Database=rask_model_only";
    private const string Sqlite = "Data Source=:memory:";

    [Fact]
    public void On_sql_server_a_link_child_and_a_ReferencesMany_are_the_same_schema_either_way()
    {
        using var hand = new HandLinkedContext(new DbContextOptionsBuilder<HandLinkedContext>().UseSqlServer(OfflineSqlServer).Options);
        using var linked = new LinkedContext(new DbContextOptionsBuilder<LinkedContext>().UseSqlServer(OfflineSqlServer).Options);

        var (forward, back) = ValueObjectMappingDiff.Between(hand, linked);

        Assert.Empty(forward);
        Assert.Empty(back);
        Assert.Equal(Lines(hand.Database.GenerateCreateScript()), Lines(linked.Database.GenerateCreateScript()));
    }

    [Fact]
    public void On_postgresql_a_link_child_and_a_ReferencesMany_are_the_same_schema_either_way()
    {
        using var hand = new HandLinkedContext(new DbContextOptionsBuilder<HandLinkedContext>().UseNpgsql(OfflinePostgres).Options);
        using var linked = new LinkedContext(new DbContextOptionsBuilder<LinkedContext>().UseNpgsql(OfflinePostgres).Options);

        var (forward, back) = ValueObjectMappingDiff.Between(hand, linked);

        Assert.Empty(forward);
        Assert.Empty(back);
        Assert.Equal(Lines(hand.Database.GenerateCreateScript()), Lines(linked.Database.GenerateCreateScript()));
    }

    [Fact]
    public void On_sqlite_a_link_child_and_a_ReferencesMany_are_the_same_schema_either_way()
    {
        using var hand = new HandLinkedContext(new DbContextOptionsBuilder<HandLinkedContext>().UseSqlite(Sqlite).Options);
        using var linked = new LinkedContext(new DbContextOptionsBuilder<LinkedContext>().UseSqlite(Sqlite).Options);

        var (forward, back) = ValueObjectMappingDiff.Between(hand, linked);

        Assert.Empty(forward);
        Assert.Empty(back);
        Assert.Equal(Lines(hand.Database.GenerateCreateScript()), Lines(linked.Database.GenerateCreateScript()));
    }

    [Fact]
    public void On_postgresql_the_set_s_table_is_keyed_owner_first_and_restricts_the_target_s_delete()
    {
        using var linked = new LinkedContext(new DbContextOptionsBuilder<LinkedContext>().UseNpgsql(OfflinePostgres).Options);

        var script = linked.Database.GenerateCreateScript();

        Assert.Contains("CONSTRAINT \"PK_WatchlistCards\" PRIMARY KEY (\"WatchlistId\", \"FuelCardId\")", script, StringComparison.Ordinal);
        Assert.Contains("REFERENCES rask_references_many.\"FuelCards\" (\"Id\") ON DELETE RESTRICT", script, StringComparison.Ordinal);
        Assert.Contains("REFERENCES rask_references_many.\"Watchlists\" (\"Id\") ON DELETE CASCADE", script, StringComparison.Ordinal);
        Assert.Contains("CONSTRAINT \"PK_CategoryCountries\" PRIMARY KEY (\"ForeignTaxProductCategoryId\", \"LandId\")", script, StringComparison.Ordinal);
    }

    // The script's lines in any order: the differ is what decides; the order of a new table's columns no migration touches.
    private static string[] Lines(string script) =>
        [.. script.Split('\n').Select(static l => l.Trim().TrimEnd(',')).Where(static l => l.Length > 0).Order(StringComparer.Ordinal)];
}
