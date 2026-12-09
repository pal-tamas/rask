using Rask.Testing.Fixture.Pumps;

namespace Rask.Testing.Database.Tests;

/// <summary>
///     A test says its tenant once — <c>TestDatabase.Start(tenant: acme)</c>, <c>database.InTenant(globex)</c> — as Rails'
///     <c>ActsAsTenant.current_tenant = …</c> in <c>setup</c>; <c>Mooring.Where(…)</c> reads in it as the app does, and
///     <c>Mooring.IgnoreQueryFilters()</c> (Rask.Testing.Data) reads what the table holds — every tenant's and the deleted
///     rows too, as Rails' <c>unscoped</c>.
/// </summary>
public sealed class TestTenantTests
{
    private static readonly Guid Acme = new("7e57a1e0-0000-4000-8000-0000000000a1");
    private static readonly Guid Globex = new("7e57a1e0-0000-4000-8000-0000000000b2");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_test_started_in_a_tenant_writes_and_reads_in_it_with_no_scope_of_its_own()
    {
        await using var database = await TestDatabase.Start<PumpsContext>(tenant: Acme, cancellationToken: Ct);

        var north = await Mooring.Lay("North", Ct);

        Assert.Equal("North", (await Mooring.Where(m => m.Id == north.Id).Single(Ct)).Name);
        Assert.Equal(Acme, (await Mooring.IgnoreQueryFilters().Single(Ct)).TenantId);
    }

    [Fact]
    public async Task A_tenant_switched_mid_test_reads_and_writes_only_its_own_rows()
    {
        await using var database = await TestDatabase.Start<PumpsContext>(tenant: Acme, cancellationToken: Ct);
        await Mooring.Lay("North", Ct);

        database.InTenant(Globex);
        await Mooring.Lay("South", Ct);

        Assert.Equal("South", (await Mooring.All.Single(Ct)).Name);
        Assert.Equal(Globex, (await Mooring.Where(m => m.Name == "South").IgnoreQueryFilters().Single(Ct)).TenantId);
    }

    [Fact]
    public async Task An_explicit_tenant_scope_wins_while_open_and_gives_the_test_its_tenant_back()
    {
        await using var database = await TestDatabase.Start<PumpsContext>(tenant: Acme, cancellationToken: Ct);

        using (TenantInFlight.Use(Globex))
        {
            await Mooring.Lay("South", Ct);
        }

        await Mooring.Lay("North", Ct);
        var rows = await Mooring.IgnoreQueryFilters().OrderBy(m => m.Name);
        Assert.Equal([("North", (Guid?)Acme), ("South", Globex)], rows.Select(m => (m.Name, m.TenantId)));
    }

    [Fact]
    public async Task A_query_in_a_test_reads_only_the_tests_tenant_as_the_app_does()
    {
        await using var database = await TestDatabase.Start<PumpsContext>(tenant: Globex, cancellationToken: Ct);
        await Mooring.Lay("South", Ct);
        database.InTenant(Acme);
        await Mooring.Lay("North", Ct);

        var mine = await Mooring.Where(m => m.Name != "").Select(m => m.Name);

        Assert.Equal(["North"], mine);
        Assert.Equal(2, await Mooring.IgnoreQueryFilters().Count(Ct));
    }

    [Fact]
    public async Task A_read_with_no_tenant_still_throws_inside_Tenant_None()
    {
        await using var database = await TestDatabase.Start<PumpsContext>(tenant: Acme, cancellationToken: Ct);

        using var none = TenantInFlight.None();

        await Assert.ThrowsAsync<InvalidOperationException>(async () => await Mooring.All);
    }

    [Fact]
    public async Task The_rows_are_every_tenants_and_the_deleted_ones_too_with_no_tenant_open()
    {
        await using var database = await TestDatabase.Start<PumpsContext>(cancellationToken: Ct);
        database.InTenant(Acme);
        var gone = await Mooring.Lay("Gone", Ct);
        await Mooring.Delete(gone.Id, cancellationToken: Ct);
        await Mooring.Lay("North", Ct);
        database.InTenant(Globex);
        await Mooring.Lay("South", Ct);

        using var none = TenantInFlight.None();
        var rows = await Mooring.IgnoreQueryFilters().OrderBy(m => m.Name);

        Assert.Equal([("Gone", (Guid?)Acme), ("North", Acme), ("South", Globex)], rows.Select(m => (m.Name, m.TenantId)));
    }

    [Fact]
    public async Task The_app_under_tests_aggregates_have_it_too()
    {
        await using var database = await TestDatabase.Start<PumpsContext>(cancellationToken: Ct);

        var pumps = await Pump.IgnoreQueryFilters().Count(Ct);

        Assert.Equal(0, pumps);
    }

    [Fact]
    public async Task A_tenant_is_its_number_as_Tenant_Use_carries_one()
    {
        await using var database = await TestDatabase.Start<PumpsContext>(tenant: 42, cancellationToken: Ct);

        await Mooring.Lay("North", Ct);

        Assert.Equal(new Guid("00000000-0000-0000-0000-00000000002a"), (await Mooring.IgnoreQueryFilters().Single(Ct)).TenantId);
    }

    [Fact]
    public async Task A_fixtures_database_started_in_a_tenant_stands_each_bound_test_in_it()
    {
        // Started in a flow of its own, as a fixture's InitializeAsync starts it: it reaches the test only when bound.
        await using var database = await Task.Run(() => TestDatabase.Start<PumpsContext>(tenant: Acme, cancellationToken: Ct), Ct);

        using (database.Bind())
        {
            await Mooring.Lay("North", Ct);
        }

        Assert.Null(TenantInFlight.Standing);
        using var bound = database.Bind();
        Assert.Equal(Acme, (await Mooring.All.Single(Ct)).TenantId);
    }
}
