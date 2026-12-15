using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Testing.Database.Tests;

/// <summary>
///     An operator's shift at a dock — one operator per dock at a time, and a ticket printed once: both refusals name the
///     operator of the row they collide with, through its read face's navigation (HeldRowNavigationTests).
/// </summary>
public sealed class DockShift : Aggregate<Guid>, IBelongsTo<Ledger>
{
    private DockShift() { } // EF materialization

    public BelongsTo<WharfOperator> Operator { get; private set; }

    public string Dock { get; private set; } = "";

    public string Ticket { get; private set; } = "";

    public DateTime StartsAt { get; private set; }

    public DateTime EndsAt { get; private set; }

    internal static DockShift Of(WharfOperator by, string dock, string ticket, DateTime startsAt, DateTime endsAt) =>
        new() { Operator = by, Dock = dock, Ticket = ticket, StartsAt = startsAt, EndsAt = endsAt };

    public static void Configure(EntityTypeBuilder<DockShift> b)
    {
        b.NoOverlap(x => x.Dock, x => x.StartsAt, x => x.EndsAt, held => $"{held.Dock} is {held.Operator.Name}'s then.")
            .WithinRootTenant();
        b.HasIndex(x => x.Ticket).IsUnique(taken => $"Ticket {taken.Ticket} is {taken.Operator.Name}'s.").AcrossTenants("a ticket is printed once");
    }
}
