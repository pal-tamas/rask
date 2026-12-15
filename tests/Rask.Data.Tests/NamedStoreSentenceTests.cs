using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>
///     A unique rule's sentence may name the row a value collided with (<c>IsUnique(taken =&gt; …)</c>) — read only after
///     the database refused, and never a row of another tenant's.
/// </summary>
public sealed class NamedStoreSentenceTests : IDisposable
{
    private static readonly Guid Acme = new("3c0e8f1a-7b2d-4c5e-9a6f-0000000000a1");
    private static readonly Guid Globex = new("3c0e8f1a-7b2d-4c5e-9a6f-0000000000b2");

    private readonly InMemorySqlite _sqlite = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task A_save_that_collides_names_the_row_holding_the_value_under_its_field()
    {
        await using var database = await Start();
        using var acme = TenantInFlight.Use(Acme);
        await CardHolder.Of("Ada", "C-1").Save(cancellationToken: Token);

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => CardHolder.Of("Bob", "C-1").Save(cancellationToken: Token));

        Assert.Equal(["The card is Ada's."], refused.Errors["Card"]);
        Assert.Equal(1, await CardHolder.Count(cancellationToken: Token));
    }

    [Fact]
    public async Task A_rule_over_two_columns_names_the_row_holding_both_under_each_field()
    {
        await using var database = await Start();
        using var acme = TenantInFlight.Use(Acme);
        await NumberedPermit.Of(2026, 7, "Dredging").Save(cancellationToken: Token);
        await NumberedPermit.Of(2026, 8, "Mooring").Save(cancellationToken: Token);

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(
            () => NumberedPermit.Of(2026, 7, "Diving").Save(cancellationToken: Token));

        Assert.Equal(["2026/7 is \"Dredging\"."], refused.Errors["Year"]);
        Assert.Equal(["2026/7 is \"Dredging\"."], refused.Errors["Number"]);
    }

    [Fact]
    public async Task A_rule_across_tenants_never_names_another_tenants_row_and_says_the_neutral_sentence()
    {
        await using var database = await Start();
        using (TenantInFlight.Use(Globex))
        {
            await PrintedBadge.Of("B-1", "Gus").Save(cancellationToken: Token);
        }

        using var acme = TenantInFlight.Use(Acme);
        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => PrintedBadge.Of("B-1", "Ann").Save(cancellationToken: Token));

        Assert.Equal([UniqueNaming.Message], refused.Errors["Code"]);
        Assert.DoesNotContain("Gus", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_rule_across_tenants_names_the_row_when_it_is_the_tenants_own()
    {
        await using var database = await Start();
        using var acme = TenantInFlight.Use(Acme);
        await PrintedBadge.Of("B-2", "Ann").Save(cancellationToken: Token);

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => PrintedBadge.Of("B-2", "Abe").Save(cancellationToken: Token));

        Assert.Equal(["Badge B-2 is Ann's."], refused.Errors["Code"]);
    }

    [Fact]
    public async Task A_dry_run_names_the_row_a_changed_value_would_collide_with()
    {
        await using var database = await Start();
        using var acme = TenantInFlight.Use(Acme);
        await CardHolder.Open("Ada", "C-1", Token);
        var bob = (await CardHolder.Open("Bob", "C-2", Token)).Id;

        var failures = await CardHolder.DryRunHand(bob, new RowVersion(1), "C-1", Token);

        var failure = Assert.Single(failures);
        Assert.Equal("The card is Ada's.", failure.Message);
        Assert.Contains("Card", failure.Fields);
    }

    private Task<TestDatabase> Start() => TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
