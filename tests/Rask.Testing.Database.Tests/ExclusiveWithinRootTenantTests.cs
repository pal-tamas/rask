using Microsoft.EntityFrameworkCore;
using Rask.Testing.Fixture.Stands;

namespace Rask.Testing.Database.Tests;

/// <summary>
///     An <c>Exclusive&lt;BadgeCode, Ledger&gt;</c> range on a child entity — an app's chips under their driver: one holder per
///     code at a time within the tenant, refused under the collection naming the keeper that holds it and its period —
///     asked by the dry run before the save, and held by the database at it, the row it met then looked up — and an
///     overlap that stood before the rule left standing.
/// </summary>
public sealed class ExclusiveWithinRootTenantTests
{
    private static readonly Guid Acme = new("ae5f3f6b-5e0a-4b2c-9f4e-0000000000e5");
    private static readonly Guid Globex = new("ae5f3f6b-5e0a-4b2c-9f4e-0000000000f6");
    private static readonly DateTime Day = new(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // The save asks no check first: the database refuses it, and the row it met is looked up after, through a fresh
    // context, up to the keeper that holds it.
    [Fact]
    public async Task A_code_another_keeper_holds_then_is_refused_by_the_database_naming_that_keeper()
    {
        await using var database = await TestDatabase.Start<StandsContext>(cancellationToken: Ct);
        using var acme = TenantInFlight.Use(Acme);
        var ada = await Keeper.Open("Ada", Ct);
        await Keeper.Take(ada.Id, "C-1", Day, null, "Ada's", Ct);
        var bob = await Keeper.Open("Bob", Ct);

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Keeper.Take(bob.Id, "C-1", Day.AddDays(3), null, "Bob's", Ct));

        var said = Assert.Single(refused.Errors["Badges"]);
        Assert.StartsWith("This period overlaps Ada, ", said, StringComparison.Ordinal);
        Assert.EndsWith(" – open-ended.", said, StringComparison.Ordinal);
        Assert.Empty((await Keeper.Find(bob.Id, cancellationToken: Ct)).Badges);
    }

    [Fact]
    public async Task A_hold_that_ends_where_the_next_begins_is_no_overlap()
    {
        await using var database = await TestDatabase.Start<StandsContext>(cancellationToken: Ct);
        using var acme = TenantInFlight.Use(Acme);
        var ada = await Keeper.Open("Ada", Ct);
        await Keeper.Take(ada.Id, "C-1", Day, Day.AddDays(5), "Ada's", Ct);
        var bob = await Keeper.Open("Bob", Ct);

        await Keeper.Take(bob.Id, "C-1", Day.AddDays(5), null, "Bob's", Ct);

        Assert.Single((await Keeper.Find(bob.Id, cancellationToken: Ct)).Badges);
    }

    [Fact]
    public async Task Another_tenants_hold_of_the_same_code_is_no_overlap()
    {
        await using var database = await TestDatabase.Start<StandsContext>(cancellationToken: Ct);
        using (TenantInFlight.Use(Globex))
        {
            var gus = await Keeper.Open("Gus", Ct);
            await Keeper.Take(gus.Id, "C-1", Day, null, "Gus's", Ct);
        }

        using var acme = TenantInFlight.Use(Acme);
        var ada = await Keeper.Open("Ada", Ct);

        await Keeper.Take(ada.Id, "C-1", Day, null, "Ada's", Ct);

        Assert.Single((await Keeper.Find(ada.Id, cancellationToken: Ct)).Badges);
    }

    [Fact]
    public async Task The_dry_run_refuses_before_the_save_under_the_badges_with_the_period_marked()
    {
        await using var database = await TestDatabase.Start<StandsContext>(cancellationToken: Ct);
        using var acme = TenantInFlight.Use(Acme);
        var ada = await Keeper.Open("Ada", Ct);
        await Keeper.Take(ada.Id, "C-1", Day, Day.AddDays(10), "Ada's", Ct);
        var bob = await Keeper.Open("Bob", Ct);

        var failures = await Keeper.DryRunTake(bob.Id, "C-1", Day.AddDays(9), null, "Bob's", Ct);

        var failure = Assert.Single(failures);
        Assert.StartsWith("This period overlaps Ada, ", failure.Message, StringComparison.Ordinal);
        Assert.Contains(" – ", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("open-ended", failure.Message, StringComparison.Ordinal);
        Assert.Equal(["Badges"], failure.Fields);
        Assert.Equal(["Badges[0].Period"], failure.Marked);
    }

    [Fact]
    public async Task A_keepers_own_open_hold_of_the_code_refuses_a_second_overlapping_one_naming_it_open_ended()
    {
        await using var database = await TestDatabase.Start<StandsContext>(cancellationToken: Ct);
        using var acme = TenantInFlight.Use(Acme);
        var ada = await Keeper.Open("Ada", Ct);
        await Keeper.Take(ada.Id, "C-1", Day, null, "first", Ct);

        var failures = await Keeper.DryRunTake(ada.Id, "C-1", Day.AddDays(1), null, "second", Ct);

        var said = Assert.Single(failures).Message;
        Assert.StartsWith("This period overlaps Ada, ", said, StringComparison.Ordinal);
        Assert.EndsWith(" – open-ended.", said, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_overlap_that_stood_before_the_rule_stands_through_an_edit_of_another_column()
    {
        await using var database = await TestDatabase.Start<StandsContext>(cancellationToken: Ct);
        using var acme = TenantInFlight.Use(Acme);
        var ada = await Keeper.Open("Ada", Ct);
        await Keeper.Take(ada.Id, "C-1", Day, null, "first", Ct);
        await Keeper.Take(ada.Id, "C-2", Day, null, "second", Ct);
        await Overlap(database.Context, from: "C-2", to: "C-1");

        var tried = await Keeper.DryRunAnnotate(ada.Id, "C-1", "checked", Ct);
        await Keeper.Annotate(ada.Id, "C-1", "checked", Ct);

        Assert.Empty(tried);
        var badges = (await Keeper.Find(ada.Id, cancellationToken: Ct)).Badges;
        Assert.Equal(["checked", "checked"], badges.Select(b => b.Note));
    }

    // Moves the badge holding `from` onto `to` behind the rule's back — the trigger set aside and put back — so the table
    // holds an overlap the rule never saw, as a table did before the rule was added to it.
    private static async Task Overlap(DbContext context, string from, string to)
    {
        var badges = context.Model.FindEntityType(typeof(KeeperBadge))!;
        var table = badges.GetTableName();
        var code = badges.FindProperty(nameof(KeeperBadge.Code))!.GetColumnName();
#pragma warning disable EF1002 // Identifiers from the model, the values parameters.
        var triggers = await context.Database
            .SqlQueryRaw<string>($"SELECT sql AS \"Value\" FROM sqlite_master WHERE type = 'trigger' AND tbl_name = '{table}' AND name LIKE '%_Update'")
            .ToListAsync(Ct);

        foreach (var trigger in triggers)
        {
            await context.Database.ExecuteSqlRawAsync($"DROP TRIGGER \"{trigger.Split('"')[1]}\"", Ct);
        }

        await context.Database.ExecuteSqlRawAsync($"UPDATE \"{table}\" SET \"{code}\" = {{0}} WHERE \"{code}\" = {{1}}", [to, from], Ct);
        foreach (var trigger in triggers)
        {
            await context.Database.ExecuteSqlRawAsync(trigger, Ct);
        }
#pragma warning restore EF1002
    }
}
