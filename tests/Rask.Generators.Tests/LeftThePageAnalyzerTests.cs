using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Rask.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>RASK384: a component's own state changed after ConfigureAwait(false), where the page's repaints run beside it.</summary>
public sealed class LeftThePageAnalyzerTests
{
    [Theory]
    [InlineData("await Task.Delay(1).ConfigureAwait(false); _n = 1;", "'_n' is written")]
    [InlineData("await Task.Delay(1).ConfigureAwait(false); this._n = 1;", "'_n' is written")]
    [InlineData("await Task.Delay(1).ConfigureAwait(false); Named = \"x\";", "'Named' is written")]
    [InlineData("await Task.Delay(1).ConfigureAwait(false); _n++;", "'_n' is written")]
    [InlineData("await Task.Delay(1).ConfigureAwait(false); _n += 2;", "'_n' is written")]
    [InlineData("await Task.Delay(1).ConfigureAwait(false); Named ??= \"x\";", "'Named' is written")]
    [InlineData("await Task.Delay(1).ConfigureAwait(false); StateHasChanged();", "StateHasChanged() is called")]
    [InlineData("_n = await Read().ConfigureAwait(false);", "'_n' is written")]
    [InlineData("(_n, Named) = await Both().ConfigureAwait(false);", "'_n' is written")]
    [InlineData("(var local, Named) = await Both().ConfigureAwait(false); _ = local;", "'Named' is written")]
    [InlineData("await Task.Delay(1).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing); _n = 1;", "'_n' is written")]
    [InlineData("await new ValueTask(Task.Delay(1)).ConfigureAwait(false); _n = 1;", "'_n' is written")]
    [InlineData("await foreach (var i in Many().ConfigureAwait(false)) { _n = i; }", "'_n' is written")]
    [InlineData("while (_n < 3) { _n++; await Task.Delay(1).ConfigureAwait(false); }", "'_n' is written")]
    [InlineData("if (_n > 1) { await Task.Delay(1).ConfigureAwait(false); } _n = 1;", "'_n' is written")]
    [InlineData("if (_n > 1) { return; } await Task.Delay(1).ConfigureAwait(false); if (_n < 0) { return; } _n = 1;", "'_n' is written")]
    [InlineData("try { await Task.Delay(1).ConfigureAwait(false); return; } finally { _n = 1; }", "'_n' is written")]
    [InlineData("switch (await Read().ConfigureAwait(false)) { case 1: _n = 1; break; }", "'_n' is written")]
    public async Task A_change_that_can_run_after_it_is_reported_with_what_it_changes(string body, string said)
    {
        var diagnostics = await AnalyzeAsync("private async Task Save() { " + body + " }");

        var only = Assert.Single(diagnostics);
        Assert.Equal("RASK384", only.Id);
        Assert.Equal(
            said + " after ConfigureAwait(false), so beside this component's repaints: the page can be drawn halfway through the change; await without it",
            only.GetMessage());
        var source = await only.Location.SourceTree!.GetTextAsync(TestContext.Current.CancellationToken);
        Assert.StartsWith("ConfigureAwait", source.ToString(only.Location.SourceSpan), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("await Task.Delay(1); _n = 1;")]
    [InlineData("await Task.Delay(1).ConfigureAwait(true); _n = 1;")]
    [InlineData("await Task.Delay(1).ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing); _n = 1;")]
    [InlineData("_n = 1; await Task.Delay(1).ConfigureAwait(false);")]
    [InlineData("await Task.Delay(1).ConfigureAwait(false); var local = 1; local++; _ = local;")]
    [InlineData("await Task.Delay(1).ConfigureAwait(false); _ = new Row { Named = \"x\" };")]
    [InlineData("await Task.Delay(1).ConfigureAwait(false); _row.Named = \"x\";")]
    [InlineData("await Task.Delay(1).ConfigureAwait(false); _other.StateHasChanged();")]
    [InlineData("var later = Task.Delay(1).ConfigureAwait(false); _n = 1; await later;")]
    [InlineData("if (_n > 1) { await Task.Delay(1).ConfigureAwait(false); return; } _n = 1;")]
    [InlineData("if (_n > 1) { await Task.Delay(1).ConfigureAwait(false); throw new Exception(); } _n = 1;")]
    [InlineData("if (_n > 1) { await Task.Delay(1).ConfigureAwait(false); } else { _n = 1; }")]
    [InlineData("switch (_n) { case 1: await Task.Delay(1).ConfigureAwait(false); break; default: _n = 1; break; }")]
    [InlineData("while (true) { _n++; await Task.Delay(1).ConfigureAwait(false); return; }")]
    [InlineData("await Task.Run(async () => { await Task.Delay(1).ConfigureAwait(false); _n = 1; });")]
    [InlineData("Task Later() { _n = 1; return Task.CompletedTask; } await Later().ConfigureAwait(false);")]
    [InlineData("await using var held = new MemoryStream().ConfigureAwait(false); _n = 1;")]
    public async Task What_stays_on_the_page_or_changes_nothing_of_it_is_not_reported(string body)
    {
        var diagnostics = await AnalyzeAsync("private async Task Save() { " + body + " }");

        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData("private Func<Task> Save => async () => { await Task.Delay(1).ConfigureAwait(false); _n = 1; };")]
    [InlineData("private Task Save() { return Later(); async Task Later() { await Task.Delay(1).ConfigureAwait(false); _n = 1; } }")]
    [InlineData("protected override async Task OnMount() => _n = await Read().ConfigureAwait(false);")]
    public async Task A_lambda_a_local_function_and_a_hook_are_read_as_a_method_is(string member)
    {
        var diagnostics = await AnalyzeAsync(member);

        Assert.Equal("RASK384", Assert.Single(diagnostics).Id);
    }

    [Fact]
    public async Task Every_await_the_change_can_follow_is_reported_as_each_leaves_the_page()
    {
        var diagnostics = await AnalyzeAsync(
            "private async Task Save() { await Task.Delay(1).ConfigureAwait(false); await Task.Delay(2).ConfigureAwait(false); _n = 1; }");

        Assert.Equal(2, diagnostics.Length);
    }

    [Fact]
    public async Task A_class_that_is_no_component_is_not_read()
    {
        var diagnostics = await CompiledAnalysis.RunAsync(
            BuilderGeneratorHarness.Compile("""
                using System.Threading.Tasks;
                namespace Demo
                {
                    public sealed class Counter
                    {
                        private int _n;

                        public async Task<int> Count() { await Task.Delay(1).ConfigureAwait(false); _n = 1; return _n; }
                    }
                }
                """),
            new LeftThePageAnalyzer());

        Assert.Empty(diagnostics);
    }

    // ---------- the quick-fix ----------

    [Fact]
    public async Task The_fix_awaits_without_it_and_keeps_a_chain_s_lines()
    {
        var source = Page("""
            private async Task Save()
            {
                _n = await Read()
                    .ConfigureAwait(false);   // read
                StateHasChanged();
            }
            """);

        var fixedSource = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new LeftThePageAnalyzer(), new LeftThePageCodeFixProvider(), "RASK384", source);

        Assert.Contains("_n = await Read();   // read", fixedSource, StringComparison.Ordinal);
        Assert.DoesNotContain("ConfigureAwait", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fix_all_takes_away_every_one_before_the_change()
    {
        var source = Page(
            "private async Task Save() { await Task.Delay(1).ConfigureAwait(false); await Task.Delay(2).ConfigureAwait(false); _n = 1; }");

        var fixedSource = await CodeFixHarness.ApplyAnalyzerFixAllAsync(
            new LeftThePageAnalyzer(), new LeftThePageCodeFixProvider(), "RASK384", source);

        Assert.Contains("await Task.Delay(1); await Task.Delay(2); _n = 1;", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_fix_is_offered_for_options_that_say_more()
    {
        var source = Page(
            "private async Task Save() { await Task.Delay(1).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing); _n = 1; }");

        var offered = await CodeFixHarness.IsAnalyzerFixOfferedAsync(
            new LeftThePageAnalyzer(), new LeftThePageCodeFixProvider(), "RASK384", source);

        Assert.False(offered);
    }

    private static string Page(string members) => $$"""
        using System;
        using System.Collections.Generic;
        using System.IO;
        using System.Threading.Tasks;
        using Rask.Core;
        namespace Demo
        {
            public sealed class Row
            {
                public string Named { get; set; } = "";
            }

            public sealed partial class Page : Component
            {
                private readonly Row _row = new();
                private readonly Page _other = null!;
                private int _n;

                public string Named { get; set; } = "";

                {{members}}

                protected override Component? Render() => P[Named + _n + _row.Named];

                private static Task<int> Read() => Task.FromResult(1);

                private static Task<(int, string)> Both() => Task.FromResult((1, "x"));

                private static async IAsyncEnumerable<int> Many() { await Task.Yield(); yield return 1; }
            }
        }
        """;

    private static Task<ImmutableArray<Diagnostic>> AnalyzeAsync(string members) =>
        CompiledAnalysis.RunAsync(BuilderGeneratorHarness.Compile(Page(members)), new LeftThePageAnalyzer());
}
