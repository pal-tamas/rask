using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>
///     A store rule's sentence may name the row it is about — the rows that still point at a deleted one (<c>WhenReferenced&lt;T&gt;(refs =&gt; …)</c>), the id a reference names
///     (<c>WhenMissing(id =&gt; …)</c>) — read only after the database refused, and never a row of another tenant's.
/// </summary>
public sealed class NamedStoreSentenceTests : IDisposable
{
    private static readonly Guid Acme = new("3c0e8f1a-7b2d-4c5e-9a6f-0000000000a1");
    private static readonly Guid Globex = new("3c0e8f1a-7b2d-4c5e-9a6f-0000000000b2");

    private readonly InMemorySqlite _sqlite = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task A_refused_delete_counts_the_rows_pointing_at_it_and_names_the_first()
    {
        await using var database = await Start();
        using var acme = TenantInFlight.Use(Acme);
        var dredger = (await Dredger.Open("TNK-1", Token)).Id;
        await DredgerShift.Of("T-1", dredger).Save(cancellationToken: Token);
        await DredgerShift.Of("T-2", dredger).Save(cancellationToken: Token);

        var refused = await Assert.ThrowsAsync<InUse>(() => Dredger.Delete(dredger, cancellationToken: Token));

        Assert.Equal("2 shifts use it (e.g. T-1).", Assert.Single(refused.Failures).Message);
        Assert.Equal(1, await Dredger.Count(cancellationToken: Token));
    }

    [Fact]
    public async Task A_dry_run_of_a_delete_counts_and_names_the_same_way()
    {
        await using var database = await Start();
        using var acme = TenantInFlight.Use(Acme);
        var dredger = (await Dredger.Open("TNK-1", Token)).Id;
        await DredgerShift.Of("T-1", dredger).Save(cancellationToken: Token);

        var failures = await Dredger.DryRunDelete(dredger, 0, Token);

        Assert.Equal("1 shifts use it (e.g. T-1).", Assert.Single(failures).Message);
    }

    [Fact]
    public async Task A_delete_held_only_by_another_tenants_row_names_none_and_says_the_entitys_sentence()
    {
        await using var database = await Start();
        Guid dredger;
        using (TenantInFlight.Use(Acme))
        {
            dredger = (await Dredger.Open("TNK-1", Token)).Id;
            await DredgerShift.Of("T-9", dredger).Save(cancellationToken: Token);
        }

        await MoveShiftsTo(Globex);

        using var acme = TenantInFlight.Use(Acme);
        var refused = await Assert.ThrowsAsync<InUse>(() => Dredger.Delete(dredger, cancellationToken: Token));

        Assert.Equal(Dredger.InUse, Assert.Single(refused.Failures).Message);
    }

    [Fact]
    public async Task A_reference_to_no_row_names_the_typed_id_it_holds_under_its_field()
    {
        await using var database = await Start();
        using var acme = TenantInFlight.Use(Acme);
        var nowhere = ShipperId.Create();

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Van.Of("L-1", shipper: nowhere).Save(cancellationToken: Token));

        Assert.Equal([$"No such shipper: {nowhere.Value}."], Assert.Single(refused.Errors).Value);
    }

    [Fact]
    public async Task A_reference_to_another_tenants_row_is_named_by_its_id_as_a_missing_one_is()
    {
        await using var database = await Start();
        ShipperId theirs;
        using (TenantInFlight.Use(Globex))
        {
            var shipper = Shipper.Named("Globex Freight");
            await shipper.Save(cancellationToken: Token);
            theirs = shipper.Id;
        }

        using var acme = TenantInFlight.Use(Acme);
        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Van.Of("L-1", shipper: theirs).Save(cancellationToken: Token));

        Assert.Equal([$"No such shipper: {theirs.Value}."], Assert.Single(refused.Errors).Value);
        Assert.DoesNotContain("Globex Freight", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_referenced_entitys_sentence_names_the_id_for_a_reference_with_none_of_its_own()
    {
        await using var database = await Start();
        using var acme = TenantInFlight.Use(Acme);
        var nowhere = Guid.NewGuid();

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Van.Of("L-1", depot: nowhere).Save(cancellationToken: Token));

        Assert.Equal([$"No depot {nowhere}."], refused.Errors["VanYardId"]);
    }

    // A shift of another tenant pointing at the dredger: what no save of Rask's lets happen, written behind its back.
    private static async Task MoveShiftsTo(Guid tenant)
    {
        var context = Db.CreateContext();
        await using (context.ConfigureAwait(false))
        {
            var shifts = context.Model.FindEntityType(typeof(DredgerShift))!;
            var column = shifts.FindProperty(Columns.TenantId)!.GetColumnName();
#pragma warning disable EF1002 // Identifiers from the model, the value a parameter.
            await context.Database.ExecuteSqlRawAsync($"UPDATE \"{shifts.GetTableName()}\" SET \"{column}\" = {{0}}", [tenant.ToString().ToUpperInvariant()], Token);
#pragma warning restore EF1002
        }
    }

    private Task<TestDatabase> Start() => TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
