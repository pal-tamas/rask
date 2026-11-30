using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK210/RASK211: a project's events held to its events.manifest, the names its outbox rows may carry.</summary>
public class EventManifestAnalyzerTests
{
    private const string Events = """
        using Rask.Cqrs;
        namespace Supplies;
        public sealed record SupplyOpened(int Id) : IEvent;
        [Event("supply.closed")]
        public sealed record SupplyClosed(int Id) : IEvent;
        public sealed record NotAnEvent(int Id);
        """;

    [Fact]
    public async Task A_name_the_manifest_lists_that_no_event_answers_to_is_a_RASK210_warning_on_its_line()
    {
        var diagnostics = await RunAsync("Supplies.SupplyOpened\nsupply.closed\nTank.FuelingsToNumber\n");

        var gone = Assert.Single(diagnostics);

        Assert.Equal("RASK210", gone.Id);
        Assert.Equal(DiagnosticSeverity.Warning, gone.Severity);
        Assert.Equal(2, gone.Location.GetLineSpan().StartLinePosition.Line);
        Assert.Contains("keep an event named [Event(\"Tank.FuelingsToNumber\")] with a no-op handler", gone.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_event_the_manifest_does_not_list_is_a_RASK211_naming_the_line_to_add()
    {
        var diagnostics = await RunAsync("# stored event names\n\nSupplies.SupplyOpened\n");

        var missing = Assert.Single(diagnostics);

        Assert.Equal("RASK211", missing.Id);
        Assert.Equal(DiagnosticSeverity.Info, missing.Severity);
        Assert.Contains("add the line 'supply.closed'", missing.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_a_manifest_nothing_is_checked()
    {
        var compilation = ModelStateAnalyzerHarness.Compile(Events);

        var diagnostics = await compilation.WithAnalyzers([new EventManifestAnalyzer()]).GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);

        Assert.Empty(diagnostics);
    }

    private static async Task<ImmutableArray<Diagnostic>> RunAsync(string manifest)
    {
        var compilation = ModelStateAnalyzerHarness.Compile(Events);
        var options = new AnalyzerOptions([new Manifest("/app/events.manifest", manifest)]);

        return await compilation.WithAnalyzers([new EventManifestAnalyzer()], options).GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
    }

    private sealed class Manifest(string path, string text) : AdditionalText
    {
        public override string Path => path;

        public override SourceText GetText(CancellationToken cancellationToken = default) => SourceText.From(text);
    }
}
