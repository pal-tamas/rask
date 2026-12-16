namespace Rask.Testing.Database.Tests;

/// <summary>A tenant's berth, run by one of its operators — a reference a test's Arrange sets (ArrangeTests).</summary>
public sealed class Berth : Aggregate<Guid>
{
    public BelongsTo<Ledger>? Tenant { get; }

    private Berth() { } // EF materialization

    public string Name { get; private set; } = "";

    public BelongsTo<WharfOperator>? Operator { get; private set; }

    internal static Berth Named(string name) => new() { Name = name };
}
