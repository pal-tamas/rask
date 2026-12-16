namespace Rask.Testing.Database.Tests;

/// <summary>A tenant's berth, run by one of its operators — a reference a test's Arrange sets (ArrangeTests).</summary>
public sealed class Berth : Aggregate<Guid>, IBelongsTo<Ledger>
{
    private Berth() { } // EF materialization

    public string Name { get; private set; } = "";

    public References<WharfOperator>? Operator { get; private set; }

    internal static Berth Named(string name) => new() { Name = name };
}
