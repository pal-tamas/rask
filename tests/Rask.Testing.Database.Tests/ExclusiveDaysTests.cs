using Rask.Testing.Fixture.Stands;

namespace Rask.Testing.Database.Tests;

/// <summary>
///     An <c>Exclusive&lt;DockCode, Ledger&gt;</c> <c>DateRange</c> on a child entity: whole days, so two lets sharing
///     their boundary day overlap and the next day is free — in the dry run before the save and in the database at it —
///     and a quay with no title of its own is named by its type.
/// </summary>
public sealed class ExclusiveDaysTests
{
    private static readonly Guid Acme = new("ae5f3f6b-5e0a-4b2c-9f4e-0000000000e5");
    private static readonly DateOnly First = new(2026, 3, 1);
    private static readonly DateOnly Tenth = new(2026, 3, 10);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_let_from_the_last_day_of_another_overlaps_it_and_names_the_quay_by_its_type()
    {
        await using var database = await TestDatabase.Start<StandsContext>(cancellationToken: Ct);
        using var acme = TenantInFlight.Use(Acme);
        var north = await Quay.Open(Ct);
        await Quay.Let(north.Id, "D-1", First, Tenth, Ct);
        var south = await Quay.Open(Ct);

        var failures = await Quay.DryRunLet(south.Id, "D-1", Tenth, Tenth.AddDays(10), Ct);

        var failure = Assert.Single(failures);
        Assert.Equal($"This period overlaps Quay, {Format.Value(DateRange.Create(First, Tenth))}.", failure.Message);
        Assert.Equal(["Lets"], failure.Fields);
    }

    [Fact]
    public async Task A_let_from_the_last_day_of_another_is_refused_by_the_database_too_naming_the_quay()
    {
        await using var database = await TestDatabase.Start<StandsContext>(cancellationToken: Ct);
        using var acme = TenantInFlight.Use(Acme);
        var north = await Quay.Open(Ct);
        await Quay.Let(north.Id, "D-1", First, Tenth, Ct);
        var south = await Quay.Open(Ct);

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Quay.Let(south.Id, "D-1", Tenth, Tenth.AddDays(10), Ct));

        Assert.Equal([$"This period overlaps Quay, {Format.Value(DateRange.Create(First, Tenth))}."], refused.Errors["Lets"]);
        Assert.Empty((await Quay.Find(south.Id, cancellationToken: Ct)).Lets);
    }

    [Fact]
    public async Task A_let_from_the_day_after_another_s_last_is_free()
    {
        await using var database = await TestDatabase.Start<StandsContext>(cancellationToken: Ct);
        using var acme = TenantInFlight.Use(Acme);
        var north = await Quay.Open(Ct);
        await Quay.Let(north.Id, "D-1", First, Tenth, Ct);
        var south = await Quay.Open(Ct);

        var tried = await Quay.DryRunLet(south.Id, "D-1", Tenth.AddDays(1), Tenth.AddDays(10), Ct);
        await Quay.Let(south.Id, "D-1", Tenth.AddDays(1), Tenth.AddDays(10), Ct);

        Assert.Empty(tried);
        Assert.Single((await Quay.Find(south.Id, cancellationToken: Ct)).Lets);
    }

    [Fact]
    public async Task A_one_day_let_on_another_s_first_day_overlaps_it()
    {
        await using var database = await TestDatabase.Start<StandsContext>(cancellationToken: Ct);
        using var acme = TenantInFlight.Use(Acme);
        var north = await Quay.Open(Ct);
        await Quay.Let(north.Id, "D-1", First, Tenth, Ct);
        var south = await Quay.Open(Ct);

        var failures = await Quay.DryRunLet(south.Id, "D-1", First.AddDays(-5), First, Ct);

        Assert.Single(failures);
    }
}
