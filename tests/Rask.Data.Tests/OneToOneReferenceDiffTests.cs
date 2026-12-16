using Microsoft.EntityFrameworkCore;
using Rask.Data.Tests.Shapes;
using Rask.Data.Tests.Shapes.HandOneToOne;
using Rask.Data.Tests.Shapes.OneToOne;

namespace Rask.Data.Tests;

/// <summary>
///     A hand-written one-to-one (<c>WithOne()</c>) moved to a <c>References</c> with a unique index over it writes no
///     migration: the unique index is the whole of what the database holds of "one".
/// </summary>
public sealed class OneToOneReferenceDiffTests
{
    private const string OfflineSqlServer = "Server=localhost;Database=rask;User Id=sa;Password=x;TrustServerCertificate=true";

    [Fact]
    public void On_sqlite_the_migration_differ_finds_nothing_between_a_WithOne_and_a_uniquely_indexed_References()
    {
        using var hand = new HandOneToOneContext(OptionsLayout.LikeAddDbContext<HandOneToOneContext>().UseSqlite("Data Source=:memory:").Options);
        using var referenced = new OneToOneContext(OptionsLayout.LikeAddDbContext<OneToOneContext>().UseSqlite("Data Source=:memory:").Options);

        var (forward, back) = ValueObjectMappingDiff.Between(hand, referenced);

        Assert.Empty(forward);
        Assert.Empty(back);
    }

    [Fact]
    public void On_sql_server_offline_the_migration_differ_finds_nothing_between_a_WithOne_and_a_uniquely_indexed_References()
    {
        using var hand = new HandOneToOneContext(OptionsLayout.LikeAddDbContext<HandOneToOneContext>().UseSqlServer(OfflineSqlServer).Options);
        using var referenced = new OneToOneContext(OptionsLayout.LikeAddDbContext<OneToOneContext>().UseSqlServer(OfflineSqlServer).Options);

        var (forward, back) = ValueObjectMappingDiff.Between(hand, referenced);

        Assert.Empty(forward);
        Assert.Empty(back);
    }
}
