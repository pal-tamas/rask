using Microsoft.EntityFrameworkCore;
using Rask.Data.Tests.Shapes;
using Hand = Rask.Data.Tests.Shapes.HandReferenced;
using Referenced = Rask.Data.Tests.Shapes.Referenced;

namespace Rask.Providers.E2E.Tests;

/// <summary>
/// The no-migration condition for moving a hand-written reference to another aggregate — an id, a navigation, a configured
/// <c>HasOne&lt;T&gt;().WithMany()</c> — to one <c>References</c>, on the two server databases: the same create script, and
/// nothing for EF Core's migration differ — also for an app that removed EF Core's foreign-key index convention and wrote
/// each key's index by hand, as TA does.
/// </summary>
/// <remarks>Proved without a server — a model needs a provider but no connection.</remarks>
public sealed class ReferencesMappingDiffTests
{
    private const string OfflineSqlServer = "Server=(local);Database=rask_model_only;Trusted_Connection=True";
    private const string OfflinePostgres = "Host=localhost;Database=rask_model_only";

    [Fact]
    public void On_sql_server_a_hand_written_reference_and_a_References_are_the_same_schema()
    {
        using var hand = new Hand.HandReferencedQuarryContext(new DbContextOptionsBuilder<Hand.HandReferencedQuarryContext>().UseSqlServer(OfflineSqlServer).Options);
        using var referenced = new Referenced.ReferencedQuarryContext(new DbContextOptionsBuilder<Referenced.ReferencedQuarryContext>().UseSqlServer(OfflineSqlServer).Options);

        var (forward, back) = ValueObjectMappingDiff.Between(hand, referenced);

        Assert.Empty(forward);
        Assert.Empty(back);
        Assert.Equal(Lines(hand.Database.GenerateCreateScript()), Lines(referenced.Database.GenerateCreateScript()));
    }

    [Fact]
    public void On_postgresql_a_hand_written_reference_and_a_References_are_the_same_schema()
    {
        using var hand = new Hand.HandReferencedQuarryContext(new DbContextOptionsBuilder<Hand.HandReferencedQuarryContext>().UseNpgsql(OfflinePostgres).Options);
        using var referenced = new Referenced.ReferencedQuarryContext(new DbContextOptionsBuilder<Referenced.ReferencedQuarryContext>().UseNpgsql(OfflinePostgres).Options);

        var (forward, back) = ValueObjectMappingDiff.Between(hand, referenced);

        Assert.Empty(forward);
        Assert.Empty(back);
        Assert.Equal(Lines(hand.Database.GenerateCreateScript()), Lines(referenced.Database.GenerateCreateScript()));
    }

    [Fact]
    public void On_sql_server_an_app_without_EF_Core_s_foreign_key_index_convention_moves_to_References_with_no_migration()
    {
        using var hand = new Hand.OwnIndexesQuarryContext(new DbContextOptionsBuilder<Hand.OwnIndexesQuarryContext>().UseSqlServer(OfflineSqlServer).Options);
        using var referenced = new Referenced.OwnIndexesQuarryContext(new DbContextOptionsBuilder<Referenced.OwnIndexesQuarryContext>().UseSqlServer(OfflineSqlServer).Options);

        var (forward, back) = ValueObjectMappingDiff.Between(hand, referenced);

        Assert.Empty(forward);
        Assert.Empty(back);
        Assert.Equal(Lines(hand.Database.GenerateCreateScript()), Lines(referenced.Database.GenerateCreateScript()));
    }

    [Fact]
    public void On_postgresql_an_app_without_EF_Core_s_foreign_key_index_convention_moves_to_References_with_no_migration()
    {
        using var hand = new Hand.OwnIndexesQuarryContext(new DbContextOptionsBuilder<Hand.OwnIndexesQuarryContext>().UseNpgsql(OfflinePostgres).Options);
        using var referenced = new Referenced.OwnIndexesQuarryContext(new DbContextOptionsBuilder<Referenced.OwnIndexesQuarryContext>().UseNpgsql(OfflinePostgres).Options);

        var (forward, back) = ValueObjectMappingDiff.Between(hand, referenced);

        Assert.Empty(forward);
        Assert.Empty(back);
        Assert.Equal(Lines(hand.Database.GenerateCreateScript()), Lines(referenced.Database.GenerateCreateScript()));
    }

    // The script's lines in any order: a reference's column follows the declared ones on a new table, where a hand-written
    // id stood among them — an order no migration of an existing table ever touches.
    private static string[] Lines(string script) =>
        [.. script.Split('\n').Select(static l => l.Trim().TrimEnd(',')).Where(static l => l.Length > 0).Order(StringComparer.Ordinal)];
}
