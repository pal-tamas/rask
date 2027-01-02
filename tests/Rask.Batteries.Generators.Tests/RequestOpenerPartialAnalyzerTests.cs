using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK361: an opener takes the generated CreateRequest or UpdateRequest on an aggregate that is not partial.</summary>
public class RequestOpenerPartialAnalyzerTests
{
    private static string Truck(string modifiers, string members) => $$"""
        using System;
        using System.Threading.Tasks;
        using Rask.Data;
        namespace Fleet;
        public sealed {{modifiers}}class Truck : Aggregate<Guid>
        {
            public string Plate { get; private set; } = "";
        {{members}}
        }
        """;

    // The generator is not run here, so the request is unwritten whether or not the aggregate is partial.
    private static Task<IReadOnlyList<Diagnostic>> Analyze(string source) =>
        ModelStateAnalyzerHarness.RunAsync(new RequestOpenerPartialAnalyzer(), source, unbound: "CS0246");

    [Fact]
    public async Task A_create_opener_of_the_generated_request_on_an_aggregate_not_partial_is_RASK361()
    {
        var source = Truck("", "    public static Task<Truck> Create(CreateRequest r) => Create<Truck>(r);");

        var diagnostics = await Analyze(source);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("RASK361", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal(
            "'Truck.Create' takes the generated CreateRequest, which is nested in Truck, but Truck is not declared partial, so it is never written — declare it 'partial class Truck'",
            diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task An_update_opener_and_a_create_opener_together_are_told_once()
    {
        var source = Truck("", "    public static Task<Truck> Create(CreateRequest r) => Create<Truck>(r);\n    public void Update(UpdateRequest r) => base.Update(r);");

        var diagnostics = await Analyze(source);

        Assert.Single(diagnostics, static d => d.Id == "RASK361");
    }

    [Fact]
    public async Task A_partial_aggregate_and_an_opener_of_a_draft_of_its_own_are_not_RASK361()
    {
        var partial = Truck("partial ", "    public static Task<Truck> Create(CreateRequest r) => Create<Truck>(r);");
        var drafted = Truck("", "    public static Task<Truck> Create(Draft d) => Create<Truck>(d);\n}\npublic sealed record Draft(string Plate);\npublic static class Unused\n{");

        var diagnostics = (await Analyze(partial)).Concat(await Analyze(drafted)).ToList();

        Assert.DoesNotContain(diagnostics, static d => d.Id == "RASK361");
    }
}
