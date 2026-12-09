using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests.Uniques;

/// <summary>
///     A value no other row holds, said by the property's type — <c>Unique&lt;T, …&gt;</c> — and refused by the database's
///     index on save: under the property's field, in a sentence made of the [Display] names, within what the type arguments
///     name (the tenant, the parent, a reference, a condition), or across every tenant when they name none.
/// </summary>
/// <remarks>Each test that proves a scope writes rows for two tenants or two parents, so a key that left one out shows.</remarks>
public sealed class UniqueValueTests : IDisposable
{
    private static readonly Guid Acme = new("0f9d5a3c-7c1e-4d52-9a54-2b6f1f0c8e11");
    private static readonly Guid Globex = new("a1b2c3d4-0000-4000-8000-00000000beef");

    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task A_name_another_rider_of_the_tenant_holds_is_refused_under_the_field_in_the_display_name_of_the_type()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, () => Rider.Named("Ada").Save(cancellationToken: Ct));

        var refused = await RefusedAsync(Acme, () => Rider.Named("Ada").Save(cancellationToken: Ct));

        var failure = Assert.Single(refused.Failures);
        Assert.Equal(["Name"], failure.Fields);
        Assert.Equal(["A courier with this name already exists."], refused.Errors["Name"]);
    }

    [Fact]
    public async Task A_taken_value_other_than_the_name_is_said_in_the_words_of_its_display_name()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, () => Rider.Named("Ada", badge: "B-7").Save(cancellationToken: Ct));

        var refused = await RefusedAsync(Acme, () => Rider.Named("Bob", badge: "B-7").Save(cancellationToken: Ct));

        Assert.Equal(["Badge"], Assert.Single(refused.Failures).Fields);
        Assert.Equal(["A courier with this badge number already exists."], refused.Errors["Badge"]);
    }

    [Fact]
    public async Task The_name_another_tenant_holds_is_free_to_save()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, () => Rider.Named("Ada", badge: "B-7").Save(cancellationToken: Ct));

        await SaveAsync(Globex, () => Rider.Named("Ada", badge: "B-7").Save(cancellationToken: Ct));

        Assert.Equal(["Ada"], await NamesAsync(Acme));
        Assert.Equal(["Ada"], await NamesAsync(Globex));
    }

    [Fact]
    public async Task Riders_holding_no_badge_never_clash_over_it()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, () => Rider.Named("Ada").Save(cancellationToken: Ct));

        await SaveAsync(Acme, () => Rider.Named("Bob").Save(cancellationToken: Ct));

        Assert.Equal(["Ada", "Bob"], await NamesAsync(Acme));
    }

    [Fact]
    public async Task A_value_unique_with_no_tenant_named_is_refused_in_another_tenant_too()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, () => Rider.Named("Ada", licence: "L-1").Save(cancellationToken: Ct));

        var refused = await RefusedAsync(Globex, () => Rider.Named("Bob", licence: "L-1").Save(cancellationToken: Ct));

        Assert.Equal(["Licence"], Assert.Single(refused.Failures).Fields);
        Assert.Equal(["A courier with this licence already exists."], refused.Errors["Licence"]);
    }

    [Fact]
    public async Task A_rename_to_a_name_another_rider_holds_is_refused_and_the_row_keeps_its_name()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, () => Rider.Named("Ada").Save(cancellationToken: Ct));
        var bob = Rider.Named("Bob");
        await SaveAsync(Acme, () => bob.Save(cancellationToken: Ct));

        Exception? refused;
        using (TenantInFlight.Use(Acme))
        {
            refused = await Record.ExceptionAsync(() => Rider.Update(bob.Id, r => r.Rename("Ada"), cancellationToken: Ct));
        }

        Assert.Equal(["A courier with this name already exists."], Assert.IsAssignableFrom<UnprocessableContent>(refused).Errors["Name"]);
        Assert.Equal(["Ada", "Bob"], await NamesAsync(Acme));
    }

    [Fact]
    public async Task The_same_gate_number_in_two_concourses_is_saved()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, () => Concourse.Named("North").Opening(1).Opening(2).Save(cancellationToken: Ct));

        await SaveAsync(Acme, () => Concourse.Named("South").Opening(1).Save(cancellationToken: Ct));

        using (TenantInFlight.Use(Acme))
        {
            Assert.Equal(2, await Concourse.Count());
        }
    }

    [Fact]
    public async Task A_gate_number_twice_in_one_concourse_is_refused_under_the_gates_row()
    {
        await using var database = await StartDatabaseAsync();

        var refused = await RefusedAsync(Acme, () => Concourse.Named("North").Opening(1).Opening(2).Opening(1).Save(cancellationToken: Ct));

        var failure = Assert.Single(refused.Failures);
        Assert.Equal("A concourse gate with this number already exists.", failure.Message);
        Assert.Contains("Gates[2].Number", failure.Fields);
        Assert.All(failure.Fields, field => Assert.Matches(@"^Gates\[\d\]\.Number$", field));
    }

    [Fact]
    public async Task A_bill_number_is_free_for_another_biller_and_refused_for_the_same_one_under_both_fields()
    {
        await using var database = await StartDatabaseAsync();
        var north = Biller.Named("North");
        var south = Biller.Named("South");
        await SaveAsync(Acme, () => north.Save(cancellationToken: Ct));
        await SaveAsync(Acme, () => south.Save(cancellationToken: Ct));
        await SaveAsync(Acme, () => Bill.Of(north, "B-1").Save(cancellationToken: Ct));

        await SaveAsync(Acme, () => Bill.Of(south, "B-1").Save(cancellationToken: Ct));
        var refused = await RefusedAsync(Acme, () => Bill.Of(north, "B-1").Save(cancellationToken: Ct));

        var failure = Assert.Single(refused.Failures);
        Assert.Equal(["Biller", "Number"], failure.Fields);
        Assert.Equal("A bill with this number already exists.", failure.Message);
    }

    [Fact]
    public async Task Only_the_rows_the_condition_keeps_clash_and_a_row_it_lets_go_frees_the_value()
    {
        await using var database = await StartDatabaseAsync();
        var first = Dispatch.To("Globex Ltd");
        await SaveAsync(Acme, () => first.Save(cancellationToken: Ct));

        var whileWaiting = await RefusedAsync(Acme, () => Dispatch.To("Globex Ltd").Save(cancellationToken: Ct));
        using (TenantInFlight.Use(Acme))
        {
            await Dispatch.Update(first.Id, d => d.Send(), cancellationToken: Ct);
        }

        await SaveAsync(Acme, () => Dispatch.To("Globex Ltd").Save(cancellationToken: Ct));
        Assert.Equal(["Company"], Assert.Single(whileWaiting.Failures).Fields);
        using (TenantInFlight.Use(Acme))
        {
            Assert.Equal(2, await Dispatch.Count());
        }
    }

    [Fact]
    public async Task A_value_of_a_type_derived_from_unique_carries_its_rule_and_is_refused_under_its_field()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, () => Bale.Of("L-1", "S-1").Save(cancellationToken: Ct));

        var refused = await RefusedAsync(Acme, () => Bale.Of("L-1", "S-2").Save(cancellationToken: Ct));
        await SaveAsync(Globex, () => Bale.Of("L-1", "S-1").Save(cancellationToken: Ct));

        Assert.Equal(["Label"], Assert.Single(refused.Failures).Fields);
        Assert.Equal(["A bale with this label already exists."], refused.Errors["Label"]);
    }

    [Fact]
    public async Task A_derived_value_with_a_condition_of_its_own_clashes_only_among_the_rows_it_keeps()
    {
        await using var database = await StartDatabaseAsync();
        var closed = Bale.Of("L-1", "S-1");
        await SaveAsync(Acme, () => closed.Save(cancellationToken: Ct));
        using (TenantInFlight.Use(Acme))
        {
            await Bale.Update(closed.Id, b => b.Close(), cancellationToken: Ct);
        }

        await SaveAsync(Acme, () => Bale.Of("L-2", "S-1").Save(cancellationToken: Ct));
        var refused = await RefusedAsync(Acme, () => Bale.Of("L-3", "S-1").Save(cancellationToken: Ct));

        Assert.Equal(["Seal"], Assert.Single(refused.Failures).Fields);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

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

    private static async Task<List<string>> NamesAsync(Guid tenant)
    {
        using (TenantInFlight.Use(tenant))
        {
            var riders = await Rider.OrderBy(r => r.Name).Take(10).Select(r => r.Name);
            return [.. riders.Select(static name => name.Value.Value)];
        }
    }

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
