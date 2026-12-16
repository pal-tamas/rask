using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     RASK375: <c>BelongsTo&lt;X&gt;</c> is <c>References&lt;X&gt;</c> now, and <c>BelongsTo.Of&lt;X, TId&gt;(id)</c>
///     <c>References.Of&lt;X, TId&gt;(id)</c> — reported where the old name binds to nothing, fixed one by one or with Fix all
///     across every document of the solution.
/// </summary>
public class RetiredReferenceNameCodeFixTests
{
    private const string Vehicle = """
        using System;
        using Rask.Data;
        namespace Fleet;
        public sealed class Vehicle : Aggregate<Guid>
        {
            public string Plate { get; private set; } = "";
        }
        """;

    private static string Normal(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    private static Task<string> Fix(string source) =>
        CodeFixHarness.ApplyAnalyzerFixAsync(new RetiredReferenceNameAnalyzer(), new RetiredReferenceNameCodeFixProvider(), "RASK375", source, "Rask.Data");

    private static Task<string> FixAll(string source) =>
        CodeFixHarness.ApplyAnalyzerFixAllAsync(new RetiredReferenceNameAnalyzer(), new RetiredReferenceNameCodeFixProvider(), "RASK375", source, "Rask.Data");

    [Fact]
    public async Task An_optional_BelongsTo_property_becomes_an_optional_References()
    {
        const string source = Vehicle + """

            public sealed class Fueling : Aggregate<Guid>
            {
                public BelongsTo<Vehicle>? Vehicle { get; private set; }
            }
            """;

        var fixed_ = Normal(await Fix(source));

        Assert.Contains("public References<Vehicle>? Vehicle { get; private set; }", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("BelongsTo", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fix_all_renames_the_qualified_type_the_Of_factory_and_every_use_in_the_document()
    {
        const string source = Vehicle + """

            public sealed class Fueling : Aggregate<Guid>
            {
                public Rask.Data.BelongsTo<Vehicle> Vehicle { get; private set; }

                public BelongsTo<Vehicle>? Spare { get; private set; }

                public void Fill(Guid vehicle) => Vehicle = BelongsTo.Of<Vehicle, Guid>(vehicle);
            }
            """;

        var fixed_ = Normal(await FixAll(source));

        Assert.Contains("public Rask.Data.References<Vehicle> Vehicle { get; private set; }", fixed_, StringComparison.Ordinal);
        Assert.Contains("public References<Vehicle>? Spare { get; private set; }", fixed_, StringComparison.Ordinal);
        Assert.Contains("Vehicle = References.Of<Vehicle, Guid>(vehicle);", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("BelongsTo", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fix_all_in_the_solution_renames_every_document_in_one_pass()
    {
        const string fueling = """
            using System;
            using Rask.Data;
            namespace Fleet;
            public sealed class Fueling : Aggregate<Guid>
            {
                public BelongsTo<Vehicle>? Vehicle { get; private set; }
            }
            """;
        const string trip = """
            using System;
            using Rask.Data;
            namespace Fleet;
            public sealed class Trip : Aggregate<Guid>
            {
                public BelongsTo<Vehicle> Vehicle { get; private set; }

                public void Drive(Guid vehicle) => Vehicle = BelongsTo.Of<Vehicle, Guid>(vehicle);
            }
            """;

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAllInSolutionAsync(
            new RetiredReferenceNameAnalyzer(), new RetiredReferenceNameCodeFixProvider(), "RASK375", [fueling, trip, Vehicle], "Rask.Data");

        Assert.Contains("public References<Vehicle>? Vehicle { get; private set; }", fixed_[0], StringComparison.Ordinal);
        Assert.Contains("public References<Vehicle> Vehicle { get; private set; }", fixed_[1], StringComparison.Ordinal);
        Assert.Contains("Vehicle = References.Of<Vehicle, Guid>(vehicle);", fixed_[1], StringComparison.Ordinal);
        Assert.Equal(Normal(Vehicle), Normal(fixed_[2]));
        Assert.All(fixed_, text => Assert.DoesNotContain("BelongsTo", text, StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_apps_own_BelongsTo_type_binds_and_is_not_reported()
    {
        const string source = Vehicle + """

            public sealed class BelongsTo<T>;

            public sealed class Fueling : Aggregate<Guid>
            {
                public BelongsTo<Vehicle>? Vehicle { get; private set; }
            }
            """;

        var diagnostics = await CodeFixHarness.AnalyzerDiagnosticsAsync(new RetiredReferenceNameAnalyzer(), source, "Rask.Data");

        Assert.DoesNotContain(diagnostics, d => d.Id == "RASK375");
    }

    [Fact]
    public async Task The_retired_name_is_reported_with_its_replacement()
    {
        const string source = Vehicle + """

            public sealed class Fueling : Aggregate<Guid>
            {
                public BelongsTo<Vehicle>? Vehicle { get; private set; }
            }
            """;

        var diagnostics = await CodeFixHarness.AnalyzerDiagnosticsAsync(new RetiredReferenceNameAnalyzer(), source, "Rask.Data");

        var reported = Assert.Single(diagnostics, d => d.Id == "RASK375");
        Assert.Equal("'BelongsTo<Vehicle>' is 'References<Vehicle>' now", reported.GetMessage(System.Globalization.CultureInfo.InvariantCulture));
    }
}
