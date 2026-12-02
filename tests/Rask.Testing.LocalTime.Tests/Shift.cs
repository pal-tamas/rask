using Microsoft.EntityFrameworkCore;

namespace Rask.Testing.LocalTime.Tests;

/// <summary>When a shift starts: a moment, kept as the app keeps its moments.</summary>
public sealed partial record ShiftStart(DateTime Value) : Moment(Value);

/// <summary>A shift, which starts at a moment.</summary>
public sealed class Shift : Aggregate<Guid>
{
    private Shift() { } // EF materialization

    public string Code { get; private set; } = "";

    public ShiftStart Start { get; private set; } = null!;

    public static Shift Starting(string code, ShiftStart start) => new() { Id = Guid.NewGuid(), Code = code, Start = start };
}

/// <summary>
///     The shifts again, under a context type of their own: EF Core builds one model per context type for the whole run,
///     so the test that keeps moments as UTC, inside <c>Test.StoredTimes</c>, builds this one and no other test does.
/// </summary>
public sealed class UtcShifts(DbContextOptions<UtcShifts> options) : RaskDbContext(options);
