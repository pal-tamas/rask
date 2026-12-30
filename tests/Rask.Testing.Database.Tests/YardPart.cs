namespace Rask.Testing.Database.Tests;

/// <summary>Where a yard's stock count starts: a day and a quantity, either of which an older row may lack.</summary>
public sealed partial record CountStart(DateTime? Date, decimal? Quantity) : Value;

/// <summary>A delivered part of a yard, which may open the yard's count — an app's supply part, as an old row may hold it.</summary>
public sealed class YardPart : Aggregate<Guid>
{
    private YardPart() { } // EF materialization

    public string Yard { get; private set; } = "";

    /// <summary>Where the count starts; null when it does not start here.</summary>
    public CountStart? Start { get; private set; }

    public static YardPart For(string yard, CountStart? start) => new() { Yard = yard, Start = start };

    public void Opens(CountStart? start) => Start = start;
}
