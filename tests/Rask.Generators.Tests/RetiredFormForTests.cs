using Rask.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     RASK337: <c>Form.For(Driver.Update, id)</c> and <c>Driver.Editor(…)</c> are retired. What stands in their place is said at
///     the call, and the quick-fix writes a <c>Form.For</c> as a form over the entry's request.
/// </summary>
public class RetiredFormForTests
{
    // An aggregate as the generators complete one, its requests written by hand.
    private const string Domain = """
        using System;
        using System.Threading.Tasks;
        using Rask.Core;
        using Rask.Data;

        namespace Fleet;

        public sealed partial class Driver : Aggregate<int>
        {
            public static Task<Driver> Create(CreateRequest r) => throw new NotImplementedException();
            public void Update(UpdateRequest r) { }
            public static Task<Driver> Hire(TakeOnRequest r) => throw new NotImplementedException();
            public void Rest(Break b) { }
            public void Leave(FarewellRequest r) { }
            public void Drive(int[] legs) { }
            public void Park() { }

            public sealed class TakeOnRequest { public string? Name { get; set; } }
            public sealed class Break { }
            public sealed class CreateRequest { public string? Name { get; set; } }
            public sealed class UpdateRequest
            {
                public string? Name { get; set; }
                public static Task<UpdateRequest> Of(int id) => throw new NotImplementedException();
            }
        }

        public sealed class Tag : Aggregate<int>
        {
            public void Rename(string name) { }
        }

        public sealed class FarewellRequest { }

        public sealed class Van : Aggregate<int>
        {
            public static Component? Editor() => null;
        }

        public static class Depot
        {
            public static Task Make() => Task.CompletedTask;
            public static int For(int number) => number;
        }

        """;

    private static readonly RetiredFormForAnalyzer Analyzer = new();
    private static readonly RetiredFormForCodeFixProvider Fix = new();

    private static string Page(string members, string rendered) => Domain + $$"""
        public sealed partial class DriverPage : Component
        {
            public int Id { get; set; }
            {{members}}
            protected override Component? Render() => {{rendered}};

            private Task Close() => Task.CompletedTask;
        }
        """;

    private static Task<string> Fixed(string source) => CodeFixHarness.ApplyAnalyzerFixAsync(Analyzer, Fix, "RASK337", source, "Rask.Data", "Rask.Ui");

    [Fact]
    public async Task A_new_ones_form_becomes_a_form_over_a_request_the_page_holds()
    {
        var fixedSource = await Fixed(Page("", "Form.For(Driver.Create)[f => [Ui.Input.Bind(() => f.Name)]]"));

        Assert.Contains("Ui.Form.Model(Model).OnSubmit(f => Driver.Create(f))[f => [Ui.Input.Bind(() => f.Name)]]", fixedSource, StringComparison.Ordinal);
        Assert.Contains("private readonly Driver.CreateRequest Model = new();", fixedSource, StringComparison.Ordinal);
        Assert.DoesNotContain("Form.For", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_stored_ones_form_becomes_a_form_over_a_query_of_its_request()
    {
        var fixedSource = await Fixed(Page("", "Form.For(Driver.Update, Id).Class(\"space-y-6\")[f => [Ui.Input.Bind(() => f.Name)]]"));

        Assert.Contains("Ui.Form.Model(Model).OnSubmit(f => Driver.Update(Id, f)).Class(\"space-y-6\")[f => [", fixedSource, StringComparison.Ordinal);
        Assert.Contains("private Query<Driver.UpdateRequest> Model => Query(() => Driver.UpdateRequest.Of(Id));", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task What_followed_a_save_follows_it_in_the_submit_in_the_order_it_ran()
    {
        var fixedSource = await Fixed(Page("", "Form.For(Driver.Create).Saved(\"Driver saved.\").OnSaved(Close).ConfirmLeave()[f => [Ui.Input.Bind(() => f.Name)]]"));

        Assert.Contains("OnSubmit(async f => { await Driver.Create(f); await Close(); Toast.Success(\"Driver saved.\"); })[f =>", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fix_all_rewrites_both_forms_of_a_page_each_over_a_model_of_its_own()
    {
        var source = Page("", "Id == 0 ? Form.For(Driver.Create)[f => [Ui.Input.Bind(() => f.Name)]] : Form.For(Driver.Update, Id)[f => [Ui.Input.Bind(() => f.Name)]]");

        var fixedSource = await CodeFixHarness.ApplyAnalyzerFixAllAsync(Analyzer, Fix, "RASK337", source, "Rask.Data", "Rask.Ui");

        Assert.Contains("private readonly Driver.CreateRequest Model = new();", fixedSource, StringComparison.Ordinal);
        Assert.Contains("private Query<Driver.UpdateRequest> UpdateModel => Query(() => Driver.UpdateRequest.Of(Id));", fixedSource, StringComparison.Ordinal);
        Assert.Contains("Ui.Form.Model(UpdateModel).OnSubmit(f => Driver.Update(Id, f))", fixedSource, StringComparison.Ordinal);
        Assert.DoesNotContain("Form.For", fixedSource, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Form.For(Driver.Create).Starting(m => m.Name = \"Nemo\")[f => [Ui.Input.Bind(() => f.Name)]]")]
    [InlineData("Id is var id ? Form.For(Driver.Update, id)[f => [Ui.Input.Bind(() => f.Name)]] : null")]
    [InlineData("Form.For(Tag.Rename, Id)[f => [Ui.Input.Bind(() => f.Name)]]")]
    [InlineData("Driver.Editor()[f => [Ui.Input.Bind(() => f.Name)]]")]
    public async Task What_is_not_mechanical_is_reported_and_offered_no_fix(string rendered)
    {
        var offered = await CodeFixHarness.IsAnalyzerFixOfferedAsync(Analyzer, Fix, "RASK337", Page("", rendered), "Rask.Data", "Rask.Ui");

        Assert.False(offered);
    }

    [Theory]
    [InlineData("Form.For(Driver.Create)[f => []]",
        "'Form.For(Driver.Create)' is retired — write 'Ui.Form.Model(Model).OnSubmit(r => Driver.Create(r))[r => …]' over a 'Driver.CreateRequest Model' the page holds")]
    [InlineData("Form.For(Driver.Update, Id)[f => []]",
        "write 'Ui.Form.Model(Model).OnSubmit(r => Driver.Update(Id, r))[r => …]' over a 'Query<Driver.UpdateRequest> Model => Query(() => Driver.UpdateRequest.Of(Id))'")]
    [InlineData("Form.For(Driver.Hire)[f => []]", "over a 'Driver.TakeOnRequest Model' the page holds")]
    [InlineData("Form.For(Tag.Rename, Id)[f => []]", "Tag has no request for it: declare 'Tag' partial")]
    [InlineData("Form.For(Driver.Rest, Id)[f => []]", "Driver has no request for it")]
    [InlineData("Form.For(Driver.Leave, Id)[f => []]", "Driver has no request for it")]
    [InlineData("Form.For(Driver.Drive, Id)[f => []]", "Driver has no request for it")]
    [InlineData("Form.For(Driver.Park, Id)[f => []]", "Driver has no request for it")]
    [InlineData("Form.For(Driver.Vanish, Id)[f => []]", "Driver has no request for it")]
    [InlineData("Form.For(_step)[f => []]", "write 'Ui.Form.Model(Model).OnSubmit(r => X.Create(r))[r => …]' over the entry's request")]
    [InlineData("Form.For(this._step)[f => []]", "over the entry's request")]
    [InlineData("Form.For(Depot.Make)[f => []]", "over the entry's request")]
    [InlineData("Driver.Editor()[f => []]", "'Driver.Editor(…)' is retired — write its two forms as pages over the list")]
    public async Task What_stands_in_its_place_is_said_at_the_call(string rendered, string said)
    {
        var diagnostics = await CodeFixHarness.AnalyzerDiagnosticsAsync(
            Analyzer, Page("private readonly Func<Task> _step = Depot.Make;", rendered), "Rask.Data", "Rask.Ui");

        var reported = Assert.Single(diagnostics);
        Assert.Equal("RASK337", reported.Id);
        Assert.Contains(said, reported.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    // A For or an Editor of anything else is what it says it is, or the compiler's to explain.
    [Theory]
    [InlineData("Form.For()")]
    [InlineData("Form.For(Driver.Update, Id, Id)")]
    [InlineData("Depot.For(Id)")]
    [InlineData("Depot.For(Driver.Create)")]
    [InlineData("Unknown.For(Driver.Create)")]
    [InlineData("Unknown.Form.For(Driver.Create)")]
    [InlineData("Van.Editor()")]
    [InlineData("Van.Editor(Id)")]
    [InlineData("Depot.Editor()")]
    [InlineData("Unknown.Editor()")]
    [InlineData("Id.Editor()")]
    [InlineData("Editor()")]
    [InlineData("Driver.Edit()")]
    public async Task A_call_that_was_never_a_retired_form_is_left_alone(string rendered)
    {
        var diagnostics = await CodeFixHarness.AnalyzerDiagnosticsAsync(Analyzer, Page("", rendered), "Rask.Data", "Rask.Ui");

        Assert.Empty(diagnostics);
    }
}
