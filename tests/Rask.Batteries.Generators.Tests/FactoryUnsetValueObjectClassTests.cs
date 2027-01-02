using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

// RASK198 on a value object that is a class: a plain class an aggregate holds, and not one nothing holds.
public class FactoryUnsetValueObjectClassTests
{
    private const string Source = """
        using Rask.Data;
        namespace Package;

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
    public async Task A_held_class_factory_leaving_a_member_unset_is_RASK198_and_a_loose_class_is_not()
    {
        var found = await ModelStateAnalyzerHarness.RunAsync(new FactoryUnsetMemberAnalyzer(), Source);

        Assert.Equal(
            ["Route.Of leaves Carrier unset"],
            found.Select(static d => d.GetMessage(System.Globalization.CultureInfo.InvariantCulture)));
    }
}
