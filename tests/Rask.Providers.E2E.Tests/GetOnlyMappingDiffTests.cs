using Microsoft.EntityFrameworkCore;
using Rask.Data.Tests.Shapes;
using Rask.Data.Tests.Shapes.GetOnly;

namespace Rask.Providers.E2E.Tests;

/// <summary>
/// The no-migration condition for declaring an aggregate's values <c>{ get; }</c> instead of <c>{ get; private set; }</c>,
/// on the two server databases: the same create script, and nothing for EF Core's migration differ.
/// </summary>
/// <remarks>Proved without a server — a model needs a provider but no connection.</remarks>
public sealed class GetOnlyMappingDiffTests
{
    private const string OfflineSqlServer = "Server=(local);Database=rask_model_only;Trusted_Connection=True";
    private const string OfflinePostgres = "Host=localhost;Database=rask_model_only";

    [Fact]
    public void On_sql_server_get_only_and_private_set_properties_are_the_same_schema()
    {
        using var getOnly = new GetOnlyMeterContext(new DbContextOptionsBuilder<GetOnlyMeterContext>().UseSqlServer(OfflineSqlServer).Options);
        using var settable = new SettableMeterContext(new DbContextOptionsBuilder<SettableMeterContext>().UseSqlServer(OfflineSqlServer).Options);

        var (forward, back) = ValueObjectMappingDiff.Between(getOnly, settable);

        Assert.Empty(forward);
        Assert.Empty(back);
        Assert.Equal(getOnly.Database.GenerateCreateScript(), settable.Database.GenerateCreateScript());
    }

    [Fact]
    public void On_postgresql_get_only_and_private_set_properties_are_the_same_schema()
    {
        using var getOnly = new GetOnlyMeterContext(new DbContextOptionsBuilder<GetOnlyMeterContext>().UseNpgsql(OfflinePostgres).Options);
        using var settable = new SettableMeterContext(new DbContextOptionsBuilder<SettableMeterContext>().UseNpgsql(OfflinePostgres).Options);

        var (forward, back) = ValueObjectMappingDiff.Between(getOnly, settable);

        Assert.Empty(forward);
        Assert.Empty(back);
        Assert.Equal(getOnly.Database.GenerateCreateScript(), settable.Database.GenerateCreateScript());
    }
}
