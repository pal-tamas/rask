using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

// RASK198 on a value object that is a class: one derived from ValueObject, and a plain class an aggregate holds.
public class FactoryUnsetValueObjectClassTests
{
    private const string Source = """
        using System.Collections.Generic;
        using Rask.Data;
        namespace Fuel;

        public sealed class Money : ValueObject
        {
            public string Currency { get; private set; }
            public static Money Of() => new() { };
            protected override IEnumerable<object?> EqualityComponents() { yield return Currency; }
        }

        public sealed class Route
        {
            public string Carrier { get; private set; }
            public static Route Of() => new();
        }

        public sealed class Loose
        {
            public string Carrier { get; private set; }
            public static Loose Of() => new();
        }

        public sealed class Delivery : Aggregate<int>
        {
            public Route Route { get; private set; }
            public static Delivery Of(Route route) => new() { Route = route };
        }
        """;

    [Fact]
    public async Task A_value_object_class_factory_leaving_a_member_unset_is_RASK198_and_a_plain_class_is_not()
    {
        var found = await ModelStateAnalyzerHarness.RunAsync(new FactoryUnsetMemberAnalyzer(), Source);

        Assert.Equal(
            ["Money.Of leaves Currency unset", "Route.Of leaves Carrier unset"],
            found.Select(static d => d.GetMessage(System.Globalization.CultureInfo.InvariantCulture)));
    }
}
