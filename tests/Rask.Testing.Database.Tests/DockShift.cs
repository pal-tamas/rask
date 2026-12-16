namespace Rask.Testing.Database.Tests;

/// <summary>A dock of a wharf: what one operator's shift holds at a time within the tenant.</summary>
public sealed partial record ShiftDock(string Value) : Text(Value, MaxLength: 20);

/// <summary>When a shift holds its dock: one operator's at a time per dock within the tenant.</summary>
public sealed partial record ShiftHours(DateTime From, DateTime? To) : Range(From, To), Exclusive<ShiftDock, Ledger>;

/// <summary>
///     An operator's shift at a dock — one operator per dock at a time: the refusal names the shift it overlaps by its
///     title, the operator it belongs to (<c>[Title] BelongsTo&lt;WharfOperator&gt;</c>), read by its key
///     (HeldRowNavigationTests).
/// </summary>
public sealed class DockShift : Aggregate<Guid>
{
    public BelongsTo<Ledger>? Tenant { get; }

    private DockShift() { } // EF materialization

    [Title]
    public BelongsTo<WharfOperator> Operator { get; private set; }

    public ShiftDock Dock { get; private set; }

    public ShiftHours Hours { get; private set; }

    internal static DockShift Of(WharfOperator by, string dock, DateTime startsAt, DateTime endsAt) =>
        new() { Operator = by, Dock = ShiftDock.Create(dock, nameof(Dock)), Hours = ShiftHours.Create(startsAt, endsAt, nameof(Hours)) };
}
