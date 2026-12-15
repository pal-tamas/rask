using Rask.Testing.Fixture.Pumps;

namespace Rask.Testing.Database.Tests;

/// <summary>
///     The row a refusal names — <c>NoOverlap(…, held =&gt; …)</c>'s and <c>IsUnique(taken =&gt; …)</c>'s — comes with the
///     rows its references point at, so the app's sentence can read <c>held.Operator.Name</c>.
/// </summary>
public sealed class HeldRowNavigationTests
{
    private static readonly Guid Acme = new("d0c5e1f7-5e0a-4b2c-9f4e-0000000000a1");
    private static readonly DateTime Day = new(2026, 3, 1, 6, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_overlapping_shift_is_refused_naming_the_operator_of_the_shift_it_overlaps()
    {
        await using var database = await TestDatabase.Start<PumpsContext>(cancellationToken: Ct);
        using var acme = TenantInFlight.Use(Acme);
        var north = WharfOperator.Named("North Crew");
        var south = WharfOperator.Named("South Crew");
        await north.Save(cancellationToken: Ct);
        await south.Save(cancellationToken: Ct);
        await DockShift.Of(north, "D-1", "T-1", Day, Day.AddHours(8)).Save(cancellationToken: Ct);

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(
            () => DockShift.Of(south, "D-1", "T-2", Day.AddHours(4), Day.AddHours(12)).Save(cancellationToken: Ct));

        Assert.Equal(["D-1 is North Crew's then."], refused.Errors["StartsAt"]);
        Assert.Equal(1, await DockShift.Count(cancellationToken: Ct));
    }

    [Fact]
    public async Task A_ticket_printed_twice_is_refused_naming_the_operator_of_the_shift_holding_it()
    {
        await using var database = await TestDatabase.Start<PumpsContext>(cancellationToken: Ct);
        using var acme = TenantInFlight.Use(Acme);
        var north = WharfOperator.Named("North Crew");
        var south = WharfOperator.Named("South Crew");
        await north.Save(cancellationToken: Ct);
        await south.Save(cancellationToken: Ct);
        await DockShift.Of(north, "D-1", "T-1", Day, Day.AddHours(8)).Save(cancellationToken: Ct);

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(
            () => DockShift.Of(south, "D-2", "T-1", Day, Day.AddHours(8)).Save(cancellationToken: Ct));

        Assert.Equal(["Ticket T-1 is North Crew's."], refused.Errors["Ticket"]);
    }
}
