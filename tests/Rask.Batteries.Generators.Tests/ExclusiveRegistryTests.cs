namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     A range that says <c>Exclusive&lt;…&gt;</c> is declared by the generated model, once per property holding it: the
///     tenant, the aggregates and the row's own values its type arguments name, and its <c>ExclusiveWhen</c> condition.
/// </summary>
public sealed class ExclusiveRegistryTests
{
    private const string Chips = """
        using System;
        using System.Linq.Expressions;
        using Rask.Data;
        using Rask.Values;
        namespace Fuel;
        public sealed partial record ChipCode(string Value) : Text(Value);
        public sealed class Shop : Aggregate<Guid>;
        public sealed class Vehicle : Aggregate<Guid> { public BelongsTo<Shop> Tenant { get; } }
        public sealed partial record HeldPeriod(DateTime From, DateTime? To) : Rask.Values.Range(From, To), Exclusive<ChipCode, Vehicle, Shop>, ExclusiveWhen<Chip>
        {
            public static Expression<Func<Chip, bool>> When => c => c.Active;
        }
        public sealed class Chip : Aggregate<Guid>
        {
            public BelongsTo<Shop> Tenant { get; }

            private Chip() { }
            public ChipCode Code { get; private set; } = null!;
            public BelongsTo<Vehicle> Vehicle { get; private set; }
            public bool Active { get; private set; }
            public HeldPeriod Period { get; private set; } = null!;
        }
        """;

    [Fact]
    public void The_range_s_rule_is_declared_with_its_key_and_condition()
    {
        var run = GeneratorHarness.Run(
            Chips,
            [new ValueObjectFactoryGenerator(), new ModelInputGenerator(), new ModelRegistryGenerator(), new ReadModelGenerator()],
            "Rask.Data", "Microsoft.EntityFrameworkCore");

        var registry = run.GeneratedSource("__RaskModelRegistry");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(
            "global::Rask.Data.ExclusiveRanges.Declare(__Fuel_Chip, \"Period\", true, new global::System.Type[] { typeof(global::Fuel.Vehicle) }, "
            + "new string[] { \"Code\" }, global::Fuel.HeldPeriod.When, \"HeldPeriod.When\");",
            registry, StringComparison.Ordinal);
    }
}
