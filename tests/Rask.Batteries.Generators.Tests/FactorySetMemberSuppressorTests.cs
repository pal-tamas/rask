using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

// RASKSUP004 — CS8618 is the compiler's own, so the snippet's real CS8618s are what the suppressor answers: spared on a
// member of an aggregate or an entity with a private or init setter, heard on a value object, a plain class and a public setter.
public class FactorySetMemberSuppressorTests
{
    private const string Chips = """
        using Rask.Data;
        using Rask.Values;
        namespace Fuel;

        public sealed partial record ChipValidity(string Value) : Text(Value, MaxLength: 20);

        public sealed class Chip : Aggregate<int>
        {
            public ChipValidity Valid { get; private set; }
            public string Code { get; init; }
            public string Note { get; set; }
            public static Chip For(ChipValidity valid) => new() { Valid = valid, Code = "c", Note = "n" };
        }

        public sealed class Reading
        {
            public string Plate { get; private set; }
        }

        public sealed class Holder
        {
            public ChipValidity Valid { get; set; }
            public string Name { get; private set; }
        }

        public sealed class Route
        {
            public string Carrier { get; private set; }
        }

        public sealed class Delivery : Aggregate<int>
        {
            public Route Route { get; private set; }
            public static Delivery Of(Route route) => new() { Route = route };
        }

        public sealed class Loose
        {
            public string Carrier { get; private set; }
        }
        """;

    [Fact]
    public async Task Rask_domain_members_and_value_records_are_spared_CS8618_and_nothing_else_is()
    {
        var surviving = await SurvivingAsync(Chips);

        Assert.Equal(["Chip.Note", "Reading.Plate", "Holder.Name", "Loose.Carrier"], surviving.Select(static s => s.Type + "." + s.Member));
    }

    [Fact]
    public async Task A_parameterless_constructors_CS8618_is_spared_and_one_with_arguments_is_heard()
    {
        var source = """
            using Rask.Data;
            namespace Fuel;

            public sealed class Tank : Entity<int>
            {
                public Tank() { }
                public Tank(int size) { Size = size; }
                public string Name { get; private set; }
                public int Size { get; private set; }
            }
            """;

        var surviving = await SurvivingAsync(source);

        Assert.Equal(["Name"], surviving.Select(static s => s.Member));
    }

    [Fact]
    public async Task A_get_only_member_of_an_aggregate_or_an_entity_is_spared_CS8618_and_one_of_a_plain_class_is_heard()
    {
        var source = """
            using Rask.Data;
            namespace Fuel;

            public sealed class Pump : Aggregate<int>
            {
                public string Serial { get; }
                public string Display => Serial + "!";
            }

            public sealed class Nozzle : Entity<int>
            {
                private Nozzle() { }
                public Nozzle(string grade) { Grade = grade; }
                public string Grade { get; }
            }

            public sealed class Gauge
            {
                public string Serial { get; }
            }
            """;

        var surviving = await SurvivingAsync(source);

        Assert.Equal([("Gauge", "Serial")], surviving);
    }

    [Fact]
    public async Task A_declared_stamp_is_spared_CS8618_at_any_accessibility_and_behind_any_constructor()
    {
        var source = """
            using Rask.Data;
            using Rask.Values;
            namespace Fuel;

            public sealed class Pump : Aggregate<int>
            {
                public Timestamp CreatedAt { get; }
                public Timestamp UpdatedAt { get; private set; }
            }

            public class Hose : Aggregate<int>
            {
                protected Timestamp CreatedAt { get; }
                private Timestamp UpdatedAt { get; }
            }

            public sealed class Nozzle : Entity<int>
            {
                public Nozzle(string grade) { Grade = grade; }
                public string Grade { get; }
                public Timestamp CreatedAt { get; }
            }

            public sealed class Gauge
            {
                public Timestamp CreatedAt { get; }
            }
            """;

        var surviving = await SurvivingAsync(source);

        Assert.Equal([("Gauge", "CreatedAt")], surviving);
    }

    private static async Task<IReadOnlyList<(string Type, string Member)>> SurvivingAsync(string source)
    {
        var compilation = ModelStateAnalyzerHarness.Compile(source);

        var all = await compilation
            .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new FactorySetMemberSuppressor()))
            .GetAllDiagnosticsAsync(TestContext.Current.CancellationToken);

        return all
            .Where(static d => d.Id == "CS8618" && !d.IsSuppressed)
            .OrderBy(static d => d.Location.SourceSpan.Start)
            .Select(static d => (Type(d), Member(d)))
            .ToList();
    }

    private static string Member(Diagnostic diagnostic)
    {
        var message = diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture);
        var open = message.IndexOf('\'', StringComparison.Ordinal);
        return message[(open + 1)..message.IndexOf('\'', open + 1)];
    }

    private static string Type(Diagnostic diagnostic) =>
        diagnostic.Location.SourceTree!.GetRoot().FindNode(diagnostic.Location.SourceSpan)
            .AncestorsAndSelf().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax>().First().Identifier.ValueText;
}
