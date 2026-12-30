using Microsoft.EntityFrameworkCore;
using Rask.Testing.Fixture.Stands;

namespace Rask.Testing.Database.Tests;

/// <summary>
///     The row an exclusive range's refusal names is named by its title — and a <c>[Title] BelongsTo&lt;X&gt;</c> by the
///     row it points at, read by its key through the tenant in flight: "This period overlaps North Crew, …".
/// </summary>
public sealed class HeldRowNavigationTests
{
    private static readonly Guid Acme = new("d0c5e1f7-5e0a-4b2c-9f4e-0000000000a1");
    private static readonly Guid Globex = new("d0c5e1f7-5e0a-4b2c-9f4e-0000000000b2");
    private static readonly DateTime Day = new(2026, 3, 1, 6, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_overlapping_shift_is_refused_naming_the_operator_of_the_shift_it_overlaps()
    {
        await using var database = await TestDatabase.Start<StandsContext>(cancellationToken: Ct);
        using var acme = TenantInFlight.Use(Acme);
        var north = WharfOperator.Named("North Crew");
        var south = WharfOperator.Named("South Crew");
        await north.Save(cancellationToken: Ct);
        await south.Save(cancellationToken: Ct);
        await DockShift.Of(north, "D-1", Day, Day.AddHours(8)).Save(cancellationToken: Ct);

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(
            () => DockShift.Of(south, "D-1", Day.AddHours(4), Day.AddHours(12)).Save(cancellationToken: Ct));

        var said = Assert.Single(refused.Errors["Hours"]);
        Assert.StartsWith("This period overlaps North Crew, ", said, StringComparison.Ordinal);
        Assert.Equal(1, await DockShift.Count(cancellationToken: Ct));
    }

    [Fact]
    public async Task Another_dock_or_a_shift_after_it_is_no_overlap()
    {
        await using var database = await TestDatabase.Start<StandsContext>(cancellationToken: Ct);
        using var acme = TenantInFlight.Use(Acme);
        var north = WharfOperator.Named("North Crew");
        await north.Save(cancellationToken: Ct);
        await DockShift.Of(north, "D-1", Day, Day.AddHours(8)).Save(cancellationToken: Ct);

        await DockShift.Of(north, "D-2", Day, Day.AddHours(8)).Save(cancellationToken: Ct);
        await DockShift.Of(north, "D-1", Day.AddHours(8), Day.AddHours(16)).Save(cancellationToken: Ct);

        Assert.Equal(3, await DockShift.Count(cancellationToken: Ct));
    }

    // The operator a shift names has gone to another tenant: no row of the tenant in flight answers to its id, so the
    // shift is named by its own type — no exception, and no other tenant's name.
    [Fact]
    public async Task A_title_whose_row_cannot_be_read_names_the_shift_by_its_type()
    {
        await using var database = await TestDatabase.Start<StandsContext>(cancellationToken: Ct);
        using var acme = TenantInFlight.Use(Acme);
        var north = WharfOperator.Named("North Crew");
        var south = WharfOperator.Named("South Crew");
        await north.Save(cancellationToken: Ct);
        await south.Save(cancellationToken: Ct);
        await DockShift.Of(north, "D-1", Day, Day.AddHours(8)).Save(cancellationToken: Ct);
        await database.Arrange<WharfOperator>(
            o => o.Id == north.Id, set => set.SetProperty(o => EF.Property<Guid?>(o, "TenantId"), Globex), Ct);

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(
            () => DockShift.Of(south, "D-1", Day.AddHours(4), Day.AddHours(12)).Save(cancellationToken: Ct));

        var said = Assert.Single(refused.Errors["Hours"]);
        Assert.StartsWith("This period overlaps Dock shift, ", said, StringComparison.Ordinal);
        Assert.DoesNotContain("North Crew", said, StringComparison.Ordinal);
    }
}
