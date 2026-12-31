using System.Globalization;

namespace Rask.Generators.Tests;

/// <summary>A step written by hand keeps what it is told in a field: which of a component's fields those are, and the one that can't be told apart from its own state.</summary>
public sealed class HandStepsGeneratorTests
{
    [Fact]
    public void Every_field_only_the_steps_write_is_read_and_written()
    {
        var run = Run("""
            private string _heading = "";
            private int? _most;
            private Func<string, string> _cell = static s => s;
            private int _pressed;

            public Table Heading(string heading) { _heading = heading; return this; }

            public Table AtMost(int most) => Kept(most);

            public Component this[Func<string, string> cell] { get { _cell = cell; return this; } }

            private Table Kept(int most) { Keep(most); return this; }

            private void Keep(int most) => _most = most;

            protected override Component? Render() => Button.OnClick(() => _pressed++)[_heading + _most + _cell("") + _pressed];
            """);

        var generated = Assert.Single(Sources(run), static s => s.HintName.EndsWith(".HandSteps.g.cs", StringComparison.Ordinal)).SourceText.ToString();
        Assert.Contains("var at = base.ReadHandSteps(said);", generated, StringComparison.Ordinal);
        Assert.Contains("said[at++] = this._cell;\nsaid[at++] = this._heading;\nsaid[at++] = this._most;\nreturn at;", generated, StringComparison.Ordinal);
        Assert.Empty(run.Diagnostics);
    }

    [Theory]
    [InlineData("Button.OnClick(() => _open = !_open)[_open ? \"-\" : \"+\"]", "")]
    [InlineData("Button[_open ? \"-\" : \"+\"]", "protected override Task OnMount() { _open = false; return Task.CompletedTask; }")]
    public void A_field_the_component_writes_elsewhere_too_is_said(string drawn, string member)
    {
        var run = Run($$"""
            private bool _open;

            public Table Open(bool open) { _open = open; return this; }

            {{member}}

            protected override Component? Render() => {{drawn}};
            """);

        var said = Assert.Single(run.Diagnostics);
        Assert.Equal("RASK393", said.Id);
        Assert.Contains("'Open' keeps what it is told in '_open'", said.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.DoesNotContain(Sources(run), static s => s.HintName.EndsWith(".HandSteps.g.cs", StringComparison.Ordinal));
    }

    [Fact]
    public void A_step_that_adds_to_a_collection_is_said()
    {
        var run = Run("""
            private readonly List<string> _columns = [];

            public Table Column(string name) { _columns.Add(name); return this; }

            protected override Component? Render() => Div[string.Join(' ', _columns)];
            """);

        Assert.Contains("by adding to it", Assert.Single(run.Diagnostics).GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public void A_step_that_clears_what_the_component_found_is_told_nothing()
    {
        var run = Run("""
            private string? _found;

            public Table Anew() { _found = null; return this; }

            protected override Component? Render() { _found ??= "x"; return Div[_found]; }
            """);

        Assert.Empty(run.Diagnostics);
    }

    [Fact]
    public void A_step_that_only_sets_properties_needs_nothing()
    {
        var run = Run("""
            public string? Text { get; set; }

            public Table Question(string text) { this.Text = text; return this; }

            protected override Component? Render() => Div[Text];
            """);

        Assert.Empty(run.Diagnostics);
        Assert.Empty(Sources(run));
    }

    private static GeneratorRun Run(string body) => GeneratorDriverFixture.Run([("Table.cs",
        $$"""
          using System;
          using System.Collections.Generic;
          using System.Threading.Tasks;
          using Rask.Core;

          namespace Shop;

          public sealed partial class Table : Component
          {
              {{body}}
          }
          """)], new HandStepsGenerator());

    private static IEnumerable<Microsoft.CodeAnalysis.GeneratedSourceResult> Sources(GeneratorRun run) => run.RunResult.Results.SelectMany(static r => r.GeneratedSources);
}
