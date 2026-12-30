using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>RASK385: a form whose content is a function of its model is given plain children, which it never drew.</summary>
public sealed class FormChildrenAnalyzerTests
{
    private const string Members = "private readonly Berth Model = new(); private Query<Berth> Read => Query(() => Task.FromResult(new Berth()));";

    [Theory]
    [InlineData("Ui.Form.Model(Model)[Ui.Input.Bind(() => Model.Name)]")]
    [InlineData("Ui.Form.Model(Model)[Ui.Input.Bind(() => Model.Name), Ui.Button.Submit[\"Save\"]]")]
    [InlineData("Ui.Form.Model(Model).OnSubmit(Save).Class(\"grid\")[\"Name\"]")]
    [InlineData("Ui.Form.Model(Model)[Model.Lines.Select(line => (Component)Ui.Text[line])]")]
    [InlineData("Ui.Form.Model(Model)[\"Lines\", Model.Lines.Select(line => Ui.Text[line])]")]
    [InlineData("Ui.Form.Model(Read)[Ui.Input.Bind(() => Model.Name)]")]
    [InlineData("Form.Model(Read)[Ui.Input.Bind(() => Model.Name)]")]
    [InlineData("Div[Ui.Form.Model(Model)[\"Name\"]]")]
    public async Task Plain_children_of_such_a_form_are_an_error_at_their_brackets(string rendered)
    {
        var diagnostics = await Analyzed(Page(Members, rendered));

        var only = Assert.Single(diagnostics);
        Assert.Equal("RASK385", only.Id);
        Assert.Equal(DiagnosticSeverity.Error, only.Severity);
        Assert.Equal(
            "This form draws only what its content function returns: write [r => [ … ]] and bind the fields to r",
            only.GetMessage(System.Globalization.CultureInfo.InvariantCulture));
        var source = await only.Location.SourceTree!.GetTextAsync(TestContext.Current.CancellationToken);
        Assert.StartsWith("[", source.ToString(only.Location.SourceSpan), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Ui.Form.Model(Model)[r => [Ui.Input.Bind(() => r.Name)]]")]
    [InlineData("Ui.Form.Model(Read)[r => [Ui.Input.Bind(() => r.Name)]]")]
    [InlineData("Form.Model(Read)[r => [Ui.Input.Bind(() => r.Name)]]")]
    [InlineData("Form.Model(Model)[Ui.Input.Bind(() => Model.Name)]")]
    [InlineData("Form.Model(Model)[f => [Ui.Input.Bind(() => Model.Name)]]")]
    [InlineData("Ui.Field[Ui.Input.Bind(() => Model.Name)]")]
    public async Task The_content_function_and_a_form_that_draws_its_children_are_left_alone(string rendered)
    {
        var diagnostics = await Analyzed(Page(Members, rendered));

        Assert.Empty(diagnostics);
    }

    // ---------- RASK387: the submit read off the model ----------

    [Theory]
    [InlineData("Form.Model(Model)[f => [Button.Disabled(f.Submitting)[\"Save\"]]]", "Submitting", "f")]
    [InlineData("Form.Model(Model)[f => [f.Error is not null ? \"Failed\" : null]]", "Error", "f")]
    [InlineData("Form.Model(Model).OnSubmit(Save)[(r) => { return [r.Submitting ? \"…\" : \"Save\"]; }]", "Submitting", "r")]
    [InlineData("Form.Model(Read)[r => [Button.Disabled(r.Submitting)[\"Save\"]]]", "Submitting", "r")]
    // A model with a member of that name compiles, and would mean something else without a word.
    [InlineData("Form.Model(_twice)[f => [Button.Disabled(f.Submitting)[f.Name]]]", "Submitting", "f")]
    public async Task The_submit_read_off_the_only_parameter_is_an_error_that_says_what_to_write(string rendered, string member, string model)
    {
        // The compiler has a line of its own where the model has no such member, and no other.
        var compilation = Compiled(Page(Members + Twice, rendered));
        var refused = compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(static d => d.Severity == DiagnosticSeverity.Error).Select(static d => d.Id);
        var diagnostics = await compilation.WithAnalyzers([new FormChildrenAnalyzer()]).GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);

        Assert.Equal(rendered.Contains("_twice", StringComparison.Ordinal) ? [] : ["CS1061"], refused);
        var only = Assert.Single(diagnostics);
        Assert.Equal(("RASK387", DiagnosticSeverity.Error), (only.Id, only.Severity));
        Assert.Equal(
            $"'{model}' is the form's model, and .{member} is what its submit is doing: write [({model}, submit) => [ … ]] and read submit.{member}",
            only.GetMessage(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("Form.Model(Model)[(r, submit) => [Input.Bind(() => r.Name), Button.Disabled(submit.Submitting)[submit.Error is null ? \"Save\" : \"Again\"]]]")]
    [InlineData("Form.Model(Read)[(r, submit) => [Input.Bind(() => r.Name), Button.Disabled(submit.Submitting)[\"Save\"]]]")]
    [InlineData("Form.Model(_twice)[(r, submit) => [r.Submitting ? \"mine\" : null]]")]
    [InlineData("Form.Model(_twice)[r => [Input.Bind(() => r.Submitting)]]")]
    [InlineData("Form.Model(Model)[r => [new[] { _twice }.Select(t => (Component)Div[t.Submitting ? \"a\" : \"b\"]).First()]]")]
    public async Task Both_parameters_and_a_member_of_the_models_own_are_left_alone(string rendered)
    {
        var diagnostics = await Analyzed(Page(Members + Twice, rendered));

        Assert.Empty(diagnostics);
    }

    private const string Twice = " private readonly Sender _twice = new(); private sealed class Sender { public string? Name { get; set; } public bool Submitting { get; set; } }";

    // ---------- the quick-fix ----------

    [Theory]
    [InlineData("Ui.Form.Model(Model)[Ui.Input.Bind(() => Model.Name)]", "Ui.Form.Model(Model)[r => [Ui.Input.Bind(() => r.Name)]]")]
    [InlineData("Ui.Form.Model(this.Model)[Ui.Input.Bind(() => this.Model.Name), Ui.Input.Bind(() => Model.Name)]",
        "Ui.Form.Model(this.Model)[r => [Ui.Input.Bind(() => r.Name), Ui.Input.Bind(() => r.Name)]]")]
    [InlineData("Ui.Form.Model(Model).OnSubmit(r => Save())[Ui.Input.Bind(() => Model.Name)]",
        "Ui.Form.Model(Model).OnSubmit(r => Save())[r => [Ui.Input.Bind(() => r.Name)]]")]
    [InlineData("Ui.Form.Model(Model)[\"Lines\", Model.Lines.Select(line => Ui.Text[line])]",
        "Ui.Form.Model(Model)[r => [\"Lines\", .. r.Lines.Select(line => Ui.Text[line])]]")]
    [InlineData("Ui.Form.Model(Model)[Model.Lines.Select(r => Ui.Text[r])]", "Ui.Form.Model(Model)[m => [.. m.Lines.Select(r => Ui.Text[r])]]")]
    [InlineData("Model is var r ? Ui.Form.Model(Model)[Ui.Input.Bind(() => Model.Name)] : null", "Ui.Form.Model(Model)[m => [Ui.Input.Bind(() => m.Name)]]")]
    [InlineData("Model is var held ? Ui.Form.Model(held)[Ui.Input.Bind(() => held.Name)] : null", "Ui.Form.Model(held)[r => [Ui.Input.Bind(() => r.Name)]]")]
    [InlineData("Ui.Form.Model(Model)[Ui.Input.Bind(() => Model.Name), Named(_other.Model)]",
        "Ui.Form.Model(Model)[r => [Ui.Input.Bind(() => r.Name), Named(_other.Model)]]")]
    public async Task The_fix_writes_the_content_function_over_the_model_it_is_handed(string rendered, string written)
    {
        var fixedSource = await Fixed(Page(Members, rendered));

        Assert.Contains(written, fixedSource, StringComparison.Ordinal);
        Assert.Empty(await Analyzed(fixedSource));
    }

    // The function's argument is the model as this render drew it: where that may be another object, or the content does more
    // with it than read its members, only the brackets are written.
    [Theory]
    [InlineData(Members, "Ui.Form.Model(Model)[Ui.Input.Bind(() => Model.Name), Named(Model)]")]
    [InlineData(Members, "Ui.Form.Model(Model)[Ui.Input.Bind(() => Model.Name), Named(_twin.Model)]")]
    [InlineData(Members, "Ui.Form.Model(Read)[Ui.Input.Bind(() => Model.Name)]")]
    [InlineData("private Berth Model = new(); private void Again() => Model = new();", "Ui.Form.Model(Model)[Ui.Input.Bind(() => Model.Name)]")]
    [InlineData("private Berth Model = new(); private void Again() => (this.Model, _) = (new Berth(), 1);", "Ui.Form.Model(Model)[Ui.Input.Bind(() => Model.Name)]")]
    [InlineData("private Berth Model = new(); private void Again() => Renew(ref Model);", "Ui.Form.Model(Model)[Ui.Input.Bind(() => Model.Name)]")]
    [InlineData("private Berth Model => new();", "Ui.Form.Model(Model)[Ui.Input.Bind(() => Model.Name)]")]
    [InlineData("private Berth Model { get { return new(); } }", "Ui.Form.Model(Model)[Ui.Input.Bind(() => Model.Name)]")]
    [InlineData("private Berth Model = new();", "Ui.Form.Model(Model ?? new())[Ui.Input.Bind(() => Model.Name)]")]
    public async Task The_model_keeps_its_name_where_the_function_s_argument_may_be_another(string members, string rendered)
    {
        var fixedSource = await Fixed(Page(members, rendered));

        Assert.Contains("[r => [Ui.Input.Bind(() => Model.Name)", fixedSource, StringComparison.Ordinal);
        Assert.Empty(await Analyzed(fixedSource));
    }

    [Fact]
    public async Task The_fix_keeps_the_lines_and_the_comments_between_the_brackets()
    {
        var fixedSource = await Fixed(Page("private Berth Model { get; set; } = new();", """
            Ui.Form.Model(Model).OnSubmit(Save)[
                        // the name first
                        Ui.Input.Bind(() => Model.Name),
                        Ui.Button.Submit["Save"] // and out
                    ]
            """));

        Assert.Contains("""
            Ui.Form.Model(Model).OnSubmit(Save)[r => [
                        // the name first
                        Ui.Input.Bind(() => r.Name),
                        Ui.Button.Submit["Save"] // and out
                    ]]
            """, fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_fix_is_offered_where_every_name_for_the_argument_is_taken()
    {
        var offered = await CodeFixHarness.IsAnalyzerFixOfferedAsync(
            new FormChildrenAnalyzer(), new FormChildrenCodeFixProvider(), "RASK385",
            Page(Members, "Ui.Form.Model(Model)[new[] { 1 }.Select(r => new[] { r }.Select(m => new[] { m }.Select(form => new[] { form }.Select(model => (Component)model))))]"),
            "Rask.Old");

        Assert.False(offered);
    }

    private static string Page(string members, string rendered) => $$"""
        using System;
        using System.Collections.Generic;
        using System.Linq;
        using System.Threading.Tasks;
        using Rask;
        using Rask.Old;
        using Rask.Core;
        namespace Harbour
        {
            public sealed class Berth
            {
                public string? Name { get; set; }

                public List<string> Lines { get; } = [];
            }

            public sealed class Another
            {
                public Berth Model { get; } = new();
            }

            public sealed partial class BerthPage : Component
            {
                private readonly Another _other = new();
                private readonly BerthPage _twin = null!;

                {{members}}

                protected override Component? Render() => {{rendered}};

                private Component Named(Berth berth) => Div[_other.Model.Name + berth.Name];

                private static void Renew(ref Berth berth) => berth = new();

                private Task Save() => Task.CompletedTask;
            }
        }
        """;

    private static Task<string> Fixed(string source) =>
        CodeFixHarness.ApplyAnalyzerFixAsync(new FormChildrenAnalyzer(), new FormChildrenCodeFixProvider(), "RASK385", source, "Rask.Old");

    // Compiled whole: what the fix writes has to build, and so has what is left alone.
    private static async Task<IReadOnlyList<Diagnostic>> Analyzed(string source) =>
        await CompiledAnalysis.RunAsync(Compiled(source), new FormChildrenAnalyzer());

    private static Compilation Compiled(string source) =>
        BuilderGeneratorHarness.Compile(source, references: [GeneratorDriverFixture.AssemblyReference("Rask.Old")]);
}
