using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data.Tests.Uniques;

/// <summary>
///     A unique value of several members is unique over all its columns and what its type arguments name, in that order;
///     an entity that says <c>Unique&lt;…&gt;</c> of itself is one row per what it names — a reference written twice
///     taking the row's two references in turn, a parent with a condition only among the rows it keeps.
/// </summary>
public sealed class UniqueWideTests : IDisposable
{
    private static readonly Guid Acme = new("0f9d5a3c-7c1e-4d52-9a54-2b6f1f0c8e11");
    private static readonly Guid Globex = new("a1b2c3d4-0000-4000-8000-00000000beef");
    private static readonly DateTime Noon = new(2026, 5, 4, 12, 0, 0, DateTimeKind.Utc);

    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task The_index_of_a_value_of_several_members_is_its_columns_then_the_type_arguments_in_the_order_written()
    {
        await using var database = await StartDatabaseAsync();

        var index = UniqueIndexOf<Dispensing>(database);

        Assert.Equal(["Number", "At", "Chip", "Note", "DispenserId", "TenantId"], index.Properties.Select(static p => p.Name));
        Assert.True(index.IsUnique);
    }

    [Fact]
    public async Task A_record_the_pump_already_holds_is_refused_under_the_values_fields()
    {
        await using var database = await StartDatabaseAsync();
        var pump = UwDispenser.Named("P1");
        await SaveAsync(Acme, () => pump.Save(cancellationToken: Ct));
        await SaveAsync(Acme, () => Dispensing.Of(pump, 7, Noon, "AB12", note: 3).Save(cancellationToken: Ct));

        var refused = await RefusedAsync(Acme, () => Dispensing.Of(pump, 7, Noon, "AB12", note: 3).Save(cancellationToken: Ct));

        Assert.Contains("Recorded.Number", Assert.Single(refused.Failures).Fields);
    }

    [Fact]
    public async Task A_record_that_differs_in_one_member_or_another_pump_is_saved()
    {
        await using var database = await StartDatabaseAsync();
        var first = UwDispenser.Named("P1");
        var second = UwDispenser.Named("P2");
        await SaveAsync(Acme, () => first.Save(cancellationToken: Ct));
        await SaveAsync(Acme, () => second.Save(cancellationToken: Ct));
        await SaveAsync(Acme, () => Dispensing.Of(first, 7, Noon, "AB12").Save(cancellationToken: Ct));

        await SaveAsync(Acme, () => Dispensing.Of(first, 7, Noon.AddMinutes(1), "AB12").Save(cancellationToken: Ct));
        await SaveAsync(Acme, () => Dispensing.Of(first, 7, Noon, "AB13").Save(cancellationToken: Ct));
        await SaveAsync(Acme, () => Dispensing.Of(second, 7, Noon, "AB12").Save(cancellationToken: Ct));

        Assert.Equal(4, await DispensingsAsync(Acme));
    }

    [Fact]
    public async Task The_same_record_of_another_tenant_is_saved()
    {
        await using var database = await StartDatabaseAsync();
        var acmes = UwDispenser.Named("P1");
        var globexs = UwDispenser.Named("P1");
        await SaveAsync(Acme, () => acmes.Save(cancellationToken: Ct));
        await SaveAsync(Globex, () => globexs.Save(cancellationToken: Ct));
        await SaveAsync(Acme, () => Dispensing.Of(acmes, 7, Noon, "AB12").Save(cancellationToken: Ct));

        await SaveAsync(Globex, () => Dispensing.Of(globexs, 7, Noon, "AB12").Save(cancellationToken: Ct));

        Assert.Equal(1, await DispensingsAsync(Globex));
    }

    [Fact]
    public async Task An_entity_unique_by_a_reference_written_twice_is_indexed_over_both_in_the_order_declared_then_its_parent()
    {
        await using var database = await StartDatabaseAsync();

        var index = UniqueIndexOf<UwTransfer>(database);

        Assert.Equal(["FromId", "ToId", "UwShipmentId"], index.Properties.Select(static p => p.Name));
    }

    [Fact]
    public async Task A_second_share_between_the_same_tanks_of_one_shipment_is_refused_and_the_reverse_one_is_saved()
    {
        await using var database = await StartDatabaseAsync();
        var a = UwCistern.Named("A");
        var b = UwCistern.Named("B");
        await SaveAsync(Acme, () => a.Save(cancellationToken: Ct));
        await SaveAsync(Acme, () => b.Save(cancellationToken: Ct));

        await SaveAsync(Acme, () => UwShipment.Named("S1").Moving(a, b).Moving(b, a).Save(cancellationToken: Ct));
        var refused = await RefusedAsync(Acme, () => UwShipment.Named("S2").Moving(a, b).Moving(a, b).Save(cancellationToken: Ct));

        Assert.NotEmpty(refused.Failures);
        Assert.Equal(1, await ShipmentsAsync(Acme));
    }

    [Fact]
    public async Task One_filing_of_a_shipment_is_in_force_and_any_number_are_withdrawn()
    {
        await using var database = await StartDatabaseAsync();

        await SaveAsync(Acme, () => UwShipment.Named("S1").Filed(inForce: false).Filed(inForce: false).Filed(inForce: true).Save(cancellationToken: Ct));
        var refused = await RefusedAsync(Acme, () => UwShipment.Named("S2").Filed(inForce: true).Filed(inForce: true).Save(cancellationToken: Ct));

        Assert.NotEmpty(refused.Failures);
        Assert.NotNull(UniqueIndexOf<ShipmentFiling>(database).GetFilter());
    }

    [Fact]
    public async Task A_second_claim_on_a_tank_is_refused_under_the_reference()
    {
        await using var database = await StartDatabaseAsync();
        var tank = UwCistern.Named("A");
        await SaveAsync(Acme, () => tank.Save(cancellationToken: Ct));
        await SaveAsync(Acme, () => CisternClaim.On(tank).Save(cancellationToken: Ct));

        var refused = await RefusedAsync(Acme, () => CisternClaim.On(tank).Save(cancellationToken: Ct));

        Assert.Equal(["Cistern"], Assert.Single(refused.Failures).Fields);
        Assert.Equal(["CisternId"], UniqueIndexOf<CisternClaim>(database).Properties.Select(static p => p.Name));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static IIndex UniqueIndexOf<T>(TestDatabase database) =>
        Assert.Single(database.Context.Model.FindEntityType(typeof(T))!.GetIndexes(), static i => i.IsUnique);

    private static async Task SaveAsync(Guid tenant, Func<Task> save)
    {
        using (TenantInFlight.Use(tenant))
        {
            await save();
        }
    }

    private static async Task<UnprocessableContent> RefusedAsync(Guid tenant, Func<Task> save)
    {
        using (TenantInFlight.Use(tenant))
        {
            return await Assert.ThrowsAnyAsync<UnprocessableContent>(save);
        }
    }

    private static async Task<int> DispensingsAsync(Guid tenant)
    {
        using (TenantInFlight.Use(tenant))
        {
            return await Dispensing.Count(cancellationToken: Ct);
        }
    }

    private static async Task<int> ShipmentsAsync(Guid tenant)
    {
        using (TenantInFlight.Use(tenant))
        {
            return await UwShipment.Count(cancellationToken: Ct);
        }
    }

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
