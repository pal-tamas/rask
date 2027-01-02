using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Rask.Data.Tests.Shapes.TenantIndexed;

namespace Rask.Data.Tests;

/// <summary>
///     Every tenant's aggregate is indexed by its tenant with no line of the app's: one with no index led by
///     <c>TenantId</c> gets one over <c>TenantId</c> alone, named by the app's rule; one that has such an index — its own
///     unique rule, or the line an app wrote by hand — gets nothing more, and owes no migration.
/// </summary>
/// <remarks>The migrations are proved without a server: the differ compares two models, which need a provider but no connection.</remarks>
public sealed class TenantRootIndexTests
{
    private const string Sqlite = "Data Source=:memory:";

    // The shape GetOnlyPropertyTests builds its context with: one EF Core service provider for both.
    private const string OfflineSqlServer = "Server=localhost;Database=rask;User Id=sa;Password=x;TrustServerCertificate=true";

    [Fact]
    public void A_tenants_aggregate_with_no_index_led_by_its_tenant_gets_one_over_the_tenant_alone()
    {
        using var yard = On<YardContext>(static o => new YardContext(o), sqlServer: false);

        var index = Assert.Single(IndexesOf<Corncrib>(yard));

        Assert.Equal([Columns.TenantId], index.Properties.Select(static p => p.Name));
        Assert.False(index.IsUnique);
        Assert.Null(index.GetFilter());
        Assert.Equal("ix_corncribs_tenant_id", index.GetDatabaseName());
    }

    [Fact]
    public void A_tenants_aggregate_whose_unique_rule_leads_with_the_tenant_gets_nothing_more()
    {
        using var yard = On<YardContext>(static o => new YardContext(o), sqlServer: false);

        var index = Assert.Single(IndexesOf<Tannery>(yard));

        Assert.Equal([Columns.TenantId, nameof(Tannery.Name)], index.Properties.Select(static p => p.Name));
        Assert.True(index.IsUnique);
    }

    [Fact]
    public void The_index_an_app_wrote_by_hand_is_the_only_one()
    {
        using var hand = On<HandIndexedYardContext>(static o => new HandIndexedYardContext(o), sqlServer: false);

        var index = Assert.Single(IndexesOf<Corncrib>(hand));

        Assert.Equal([Columns.TenantId], index.Properties.Select(static p => p.Name));
        Assert.Equal("ix_corncribs_tenant_id", index.GetDatabaseName());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_app_that_wrote_the_index_by_hand_owes_no_migration_once_it_deletes_the_line(bool sqlServer)
    {
        using var hand = On<HandIndexedYardContext>(static o => new HandIndexedYardContext(o), sqlServer);
        using var yard = On<YardContext>(static o => new YardContext(o), sqlServer);

        var forward = Differences(hand, yard);
        var back = Differences(yard, hand);

        Assert.Empty(forward);
        Assert.Empty(back);
        Assert.Equal(hand.Database.GenerateCreateScript(), yard.Database.GenerateCreateScript());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_app_without_the_index_gets_exactly_one_create_index_for_each_aggregate_that_lacks_one(bool sqlServer)
    {
        using var before = On<BeforeTenantIndexYardContext>(static o => new BeforeTenantIndexYardContext(o), sqlServer);
        using var yard = On<YardContext>(static o => new YardContext(o), sqlServer);

        var operations = Differences(before, yard);

        var created = Assert.IsType<CreateIndexOperation>(Assert.Single(operations));
        Assert.Equal("corncribs", created.Table);
        Assert.Equal(["tenant_id"], created.Columns);
        Assert.Equal("ix_corncribs_tenant_id", created.Name);
        Assert.False(created.IsUnique);
    }

    [Fact]
    public void On_sql_server_a_new_database_is_created_with_the_index()
    {
        using var yard = On<YardContext>(static o => new YardContext(o), sqlServer: true);

        var script = yard.Database.GenerateCreateScript();

        Assert.Contains("CREATE INDEX [ix_corncribs_tenant_id] ON [corncribs] ([tenant_id]);", script, StringComparison.Ordinal);
    }

    [Fact]
    public void The_apps_own_rule_names_the_index_whichever_order_it_is_stated_in()
    {
        using var after = On<NamedYardContext>(static o => new NamedYardContext(o), sqlServer: false);
        using var first = On<NamesFirstYardContext>(static o => new NamesFirstYardContext(o), sqlServer: false);

        var named = Assert.Single(IndexesOf<Corncrib>(after));
        var namedFirst = Assert.Single(IndexesOf<Corncrib>(first));

        Assert.Equal("corncribs_tenant_id_idx", named.GetDatabaseName());
        Assert.Equal("corncribs_tenant_id_idx", namedFirst.GetDatabaseName());
    }

    private static TContext On<TContext>(Func<DbContextOptions<TContext>, TContext> create, bool sqlServer)
        where TContext : DbContext
    {
        var options = new DbContextOptionsBuilder<TContext>().EnableServiceProviderCaching();
        return create((sqlServer ? options.UseSqlServer(OfflineSqlServer) : options.UseSqlite(Sqlite)).Options);
    }

    private static List<IIndex> IndexesOf<TEntity>(DbContext context) =>
        [.. context.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(TEntity))!.GetIndexes()];

    private static List<MigrationOperation> Differences(DbContext from, DbContext to) =>
        [.. to.GetService<IMigrationsModelDiffer>().GetDifferences(
            from.GetService<IDesignTimeModel>().Model.GetRelationalModel(),
            to.GetService<IDesignTimeModel>().Model.GetRelationalModel())];
}
