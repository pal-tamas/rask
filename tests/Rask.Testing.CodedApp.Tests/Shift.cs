namespace Rask.Testing.CodedApp.Tests;

/// <summary>When a shift starts: a moment, kept as the app keeps its moments.</summary>
public sealed partial record ShiftStart(DateTime Value) : Moment(Value);

/// <summary>A shift, which starts at a moment.</summary>
public sealed class Shift : Aggregate<Guid>
{
    private Shift() { } // EF materialization

    public string Code { get; private set; } = "";

    public ShiftStart? Start { get; private set; }

    public static Shift Starting(string code, ShiftStart start) => new() { Code = code, Start = start };
}

