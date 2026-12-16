using Rask.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

// RASK337 — Form.For is retired; its quick-fix writes the plain form: the generated entry's values as the component's own
// members, the submit the entry's version-less call, an edit's members read off the stored aggregate in OnMount, and what
// the form did once saved (Saved, OnSaved) done in the submit, visibly. The shapes are TA's and Eszaf's editors.
public class RetiredFormForCodeFixTests
{
    // What the generator gives an aggregate, written by hand: a factory entry, a step's entry by id (with and without the
    // version the caller read), and the stored properties an edit reads back.
    private const string Domain = """
        using System;
        using System.Collections.Generic;
        using System.Threading;
        using System.Threading.Tasks;
        using Rask.Core;
        using Rask.Values;

        namespace Fleet;

        public readonly record struct DriverId(int Value);
        public sealed record DriverName(string Value);
        public sealed record ChipSpec(string Code);

        public sealed class Driver
        {
            public DriverId Id { get; private set; }
            public DriverName Name { get; private set; } = new("");
            public int Seats { get; private set; }
            public string? Note { get; private set; }

            public static Task<Driver> Register(DriverName name, int seats, string? note, IReadOnlyList<ChipSpec> chips, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public static Task Change(DriverId id, RowVersion version, DriverName name, int seats, string? note, IReadOnlyList<ChipSpec> chips, CancellationToken cancellationToken = default) => throw new NotImplementedException();
            public static Task<Driver?> Find(DriverId id, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        }

        public static class Layout
        {
            public const string UnsavedChanges = "Leave?";
        }

        """;

    private static readonly RetiredFormForAnalyzer Analyzer = new();
    private static readonly RetiredFormForCodeFixProvider Fix = new();

    [Fact]
    public async Task An_edit_form_becomes_a_plain_form_over_members_read_off_the_stored_aggregate()
    {
        var source = Domain + """
            public sealed partial class DriverEditor : Component
            {
                public DriverId? DriverId { get; set; }

                protected override Component? Render() =>
                    DriverId is { } id
                        ? Form.For(Driver.Change, id).Class("space-y-6").ConfirmLeave(Layout.UnsavedChanges).Saved("Saved.")[f => [
                            Ui.Field.Bind(() => f.Name),
                            Ui.Field.Bind(() => f.Seats),
                        ]]
                        : null;
            }
            """;

        var fixedSource = await CodeFixHarness.ApplyAnalyzerFixAsync(Analyzer, Fix, "RASK337", source);

        Assert.Contains("Ui.Form.OnSubmit(async () => { await Driver.Change(id, Name!, Seats, Note, Chips); Toast.Success(\"Saved.\"); })", fixedSource, StringComparison.Ordinal);
        Assert.Contains(".Class(\"space-y-6\").ConfirmLeave(Layout.UnsavedChanges)[", fixedSource, StringComparison.Ordinal);
        Assert.Contains("Ui.Field.Bind(() => Name)", fixedSource, StringComparison.Ordinal);
        Assert.Contains("Ui.Field.Bind(() => Seats)", fixedSource, StringComparison.Ordinal);
        Assert.Contains("private DriverName? Name;", fixedSource, StringComparison.Ordinal);
        Assert.Contains("private int Seats;", fixedSource, StringComparison.Ordinal);
        Assert.Contains("private string? Note;", fixedSource, StringComparison.Ordinal);
        Assert.Contains("private List<ChipSpec> Chips = [];", fixedSource, StringComparison.Ordinal);
        Assert.Contains("protected override async Task OnMount()", fixedSource, StringComparison.Ordinal);
        Assert.Contains("if (DriverId is { } __id && await Driver.Find(__id) is { } __stored)", fixedSource, StringComparison.Ordinal);
        Assert.Contains("Name = __stored.Name;", fixedSource, StringComparison.Ordinal);
        Assert.Contains("Seats = __stored.Seats;", fixedSource, StringComparison.Ordinal);
        Assert.DoesNotContain("Form.For", fixedSource, StringComparison.Ordinal);
        Assert.DoesNotContain("version", fixedSource.Substring(fixedSource.IndexOf("class DriverEditor", StringComparison.Ordinal)), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Fix_all_writes_a_create_and_an_edit_side_by_side_over_one_set_of_members()
    {
        var source = Domain + """
            public sealed partial class DriverEditor : Component
            {
                public DriverId? DriverId { get; set; }

                protected override Component? Render() =>
                    DriverId is { } id
                        ? Form.For(Driver.Change, id).Saved("Saved.")[f => [Ui.Field.Bind(() => f.Name)]]
                        : Form.For(Driver.Register).Starting(m => m.Chips.Add(new(""))).Saved("Saved.")[f => [Ui.Field.Bind(() => f.Name)]];
            }
            """;

        var fixedSource = await CodeFixHarness.ApplyAnalyzerFixAllAsync(Analyzer, Fix, "RASK337", source);

        Assert.DoesNotContain("Form.For", fixedSource, StringComparison.Ordinal);
        Assert.Contains("await Driver.Change(id, Name!, Seats, Note, Chips);", fixedSource, StringComparison.Ordinal);
        Assert.Contains("await Driver.Register(Name!, Seats, Note, Chips);", fixedSource, StringComparison.Ordinal);
        Assert.DoesNotContain("Starting", fixedSource, StringComparison.Ordinal);
        Assert.Equal(1, Count(fixedSource, "private DriverName? Name;"));
        Assert.Equal(1, Count(fixedSource, "protected override async Task OnMount()"));
    }

    [Fact]
    public async Task What_ran_once_saved_runs_after_the_entry_and_a_missing_record_step_is_dropped()
    {
        var source = Domain + """
            public sealed partial class DriverForm : Component
            {
                public DriverId Id { get; set; }

                public Func<Task> OnDone { get; set; } = () => Task.CompletedTask;

                protected override Component? Render() =>
                    Form.For(Driver.Change, Id).OnSaved(async () => await OnDone.Invoke()).Missing(Ui.Callout.Danger.Heading("Gone"))[f => Fields(() => f.Name)];

                private Component Fields(System.Linq.Expressions.Expression<Func<DriverName?>> name) => Ui.Field.Bind(name);
            }
            """;

        var fixedSource = await CodeFixHarness.ApplyAnalyzerFixAsync(Analyzer, Fix, "RASK337", source);

        Assert.Contains("Ui.Form.OnSubmit(async () => { await Driver.Change(Id, Name!, Seats, Note, Chips); await OnDone.Invoke(); })[Fields(() => Name)]", fixedSource, StringComparison.Ordinal);
        Assert.DoesNotContain("Missing", fixedSource, StringComparison.Ordinal);
        Assert.Contains("if (Id is { } __id && await Driver.Find(__id) is { } __stored)", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_form_with_nothing_after_the_save_submits_the_entrys_call_alone()
    {
        var source = Domain + """
            public sealed partial class NewDriver : Component
            {
                protected override Component? Render() => Form.For(Driver.Register)[f => Ui.Field.Bind(() => f.Note)];
            }
            """;

        var fixedSource = await CodeFixHarness.ApplyAnalyzerFixAsync(Analyzer, Fix, "RASK337", source);

        Assert.Contains("Ui.Form.OnSubmit(() => Driver.Register(Name!, Seats, Note, Chips))[Ui.Field.Bind(() => Note)]", fixedSource, StringComparison.Ordinal);
        Assert.DoesNotContain("OnMount", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_existing_async_OnMount_takes_the_read_first()
    {
        var source = Domain + """
            public sealed partial class DriverForm : Component
            {
                public DriverId Id { get; set; }
                private bool _loaded;

                protected override async Task OnMount()
                {
                    await Task.Yield();
                    _loaded = true;
                }

                protected override Component? Render() => Form.For(Driver.Change, Id)[f => Ui.Field.Bind(() => f.Name)];
            }
            """;

        var fixedSource = await CodeFixHarness.ApplyAnalyzerFixAsync(Analyzer, Fix, "RASK337", source);

        Assert.Equal(1, Count(fixedSource, "OnMount()"));
        Assert.True(
            fixedSource.IndexOf("await Driver.Find(__id)", StringComparison.Ordinal) < fixedSource.IndexOf("await Task.Yield();", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_expression_bodied_async_OnMount_becomes_a_block_that_reads_first()
    {
        var source = Domain + """
            public sealed partial class DriverForm : Component
            {
                public DriverId Id { get; set; }
                private int _count;

                protected override async Task OnMount() => _count = await Task.FromResult(1);

                protected override Component? Render() => Form.For(Driver.Change, Id)[f => Ui.Field.Bind(() => f.Name)];
            }
            """;

        var fixedSource = await CodeFixHarness.ApplyAnalyzerFixAsync(Analyzer, Fix, "RASK337", source);

        Assert.Equal(1, Count(fixedSource, "OnMount()"));
        Assert.Contains("_count = await Task.FromResult(1);", fixedSource, StringComparison.Ordinal);
        Assert.True(
            fixedSource.IndexOf("await Driver.Find(__id)", StringComparison.Ordinal) < fixedSource.IndexOf("_count = await", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_form_for_not_over_rasks_form_is_not_reported()
    {
        var source = Domain + """
            public static class Form
            {
                public static object For(Func<DriverName, int, string?, IReadOnlyList<ChipSpec>, CancellationToken, Task<Driver>> op) => op;
            }

            public sealed class Elsewhere
            {
                private readonly object _form = Form.For(Driver.Register);
            }
            """;

        var offered = await CodeFixHarness.AnalyzerReportsAsync(Analyzer, "RASK337", source);

        Assert.False(offered);
    }

    private static int Count(string text, string part)
    {
        var count = 0;
        for (var at = text.IndexOf(part, StringComparison.Ordinal); at >= 0; at = text.IndexOf(part, at + part.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }
}
