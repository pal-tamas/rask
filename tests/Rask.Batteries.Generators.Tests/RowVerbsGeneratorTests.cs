using System.Globalization;
using Microsoft.CodeAnalysis;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     A list the aggregate writes through its own verbs — <c>AddLine</c>, and if written <c>ChangeLine</c> and
///     <c>RemoveLine</c> — rides as rows on the form of every other operation; where the verbs do not fit the convention,
///     the form is the one it was.
/// </summary>
public sealed class RowVerbsGeneratorTests
{
    private const string Full = """
        public void AddLine(string product, int quantity) => Lines.Add(OrderLine.For(product, quantity));
        public void ChangeLine(System.Guid line, int quantity) { }
        public void RemoveLine(System.Guid line) { }
        """;

    [Fact]
    public void Every_other_operations_request_holds_the_rows_and_calls_the_three_verbs_removes_then_adds_then_changes()
    {
        var run = Run(Ordered(Full));

        var forms = run.GeneratedSource("Shop.Order.OperationForms");
        var customer = Request(forms, "ChangeCustomerRequest");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("written through <c>AddLine</c>, <c>ChangeLine</c> and <c>RemoveLine</c>", customer, StringComparison.Ordinal);
        Assert.Contains("public LinesRows Lines { get; set; } = [];", customer, StringComparison.Ordinal);
        // Of fills a row per stored line, with its id.
        Assert.Contains("Lines = new global::Shop.Order.ChangeCustomerRequest.LinesRows([.. global::System.Linq.Enumerable.Select(aggregate.Lines, ", forms, StringComparison.Ordinal);
        Assert.Contains("global::Rask.Data.GeneratedRowVerbs.Around<global::Shop.Order>(id!, (__aggregate, __token) => ChangeCustomerVerbs(__aggregate, request, __v_Lines, __token));", forms, StringComparison.Ordinal);
        var verbs = forms[forms.IndexOf("ChangeCustomerVerbs(global::Shop.Order __aggregate", StringComparison.Ordinal)..];
        var remove = verbs.IndexOf("__aggregate.RemoveLine(", StringComparison.Ordinal);
        var add = verbs.IndexOf("__aggregate.AddLine(", StringComparison.Ordinal);
        var change = verbs.IndexOf("__aggregate.ChangeLine(", StringComparison.Ordinal);
        Assert.True(remove >= 0 && remove < add && add < change, "removes, then adds, then changes:\n" + verbs);
        // Only a request read with Of takes away the lines it holds no row for.
        Assert.Contains("foreach (var __child in input.__Read ? global::System.Linq.Enumerable.ToList(__aggregate.Lines) : [])", forms, StringComparison.Ordinal);
        Assert.Contains("public sealed record LinesVerbRow(string Product, int Quantity, ", forms, StringComparison.Ordinal);
        Assert.Contains("global::Rask.Data.GeneratedRowVerbs.Around<global::Shop.Order>(", forms, StringComparison.Ordinal);
        Assert.Contains("__aggregate.AddLine(__r.Product, __r.Quantity)", forms, StringComparison.Ordinal);
        Assert.Contains("__aggregate.ChangeLine(__id, __r.Quantity)", forms, StringComparison.Ordinal);
        Assert.Contains("__aggregate.RemoveLine(__child.Id)", forms, StringComparison.Ordinal);
        // The product is the add's alone: moved on a stored row, it is refused rather than dropped.
        Assert.Contains("GeneratedRowVerbs.Unchangeable(__at + \".Product\")", forms, StringComparison.Ordinal);
        Assert.DoesNotContain("GeneratedRowVerbs.Kept(", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void The_verbs_own_requests_and_every_Form_For_input_hold_no_rows()
    {
        var run = Run(Ordered(Full));

        var forms = run.GeneratedSource("Shop.Order.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        foreach (var verb in new[] { "AddLineRequest", "ChangeLineRequest", "RemoveLineRequest" })
        {
            Assert.DoesNotContain("written through", Request(forms, verb), StringComparison.Ordinal);
        }

        foreach (var input in new[] { "OrderChangeCustomerInput", "OrderAddLineInput" })
        {
            Assert.DoesNotContain("Lines", Input(forms, input), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void An_add_alone_refuses_a_changed_row_and_a_row_taken_away()
    {
        var run = Run(Ordered("public void AddLine(string product, int quantity) => Lines.Add(OrderLine.For(product, quantity));"));

        var forms = run.GeneratedSource("Shop.Order.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("written through <c>AddLine</c>:", Request(forms, "ChangeCustomerRequest"), StringComparison.Ordinal);
        Assert.Contains("GeneratedRowVerbs.Kept(null)", forms, StringComparison.Ordinal);
        Assert.Contains("GeneratedRowVerbs.Unchangeable(__at + \".Quantity\")", forms, StringComparison.Ordinal);
        Assert.DoesNotContain("ChangeLine(", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void An_async_verb_is_awaited_and_its_Authorize_asked()
    {
        var run = Run(Ordered("""
            [Microsoft.AspNetCore.Authorization.Authorize(Roles = "Clerk")]
            public async System.Threading.Tasks.Task AddLine(string product, int quantity) { await System.Threading.Tasks.Task.Yield(); Lines.Add(OrderLine.For(product, quantity)); }
            """));

        var forms = run.GeneratedSource("Shop.Order.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("await __aggregate.AddLine(__r.Product, __r.Quantity).ConfigureAwait(false);", forms, StringComparison.Ordinal);
        Assert.Contains("GeneratedRowVerbs.Demand(__aggregate, \"AddLine\", cancellationToken)", forms, StringComparison.Ordinal);
    }

    [Theory]
    // No add verb: the list has no rows, whatever else is written.
    [InlineData("public void ChangeLine(System.Guid line, int quantity) { } public void RemoveLine(System.Guid line) { }",
        "'Order.ChangeLine'", "there is no 'AddLine(…)' to add a row with")]
    // An add taking a value the child holds nothing of: no row could be read off the line.
    [InlineData("public void AddLine(string product, int quantity, string note) { }",
        "'Order.AddLine'", "its parameter 'note' names nothing OrderLine holds")]
    // A change taking a value the add does not: a row could not say it.
    [InlineData("public void AddLine(string product, int quantity) { } public void ChangeLine(System.Guid line, decimal quantity) { }",
        "'Order.AddLine'", "'ChangeLine' takes 'quantity' (decimal), which 'AddLine' does not take")]
    // Two adds: an overload names no verb.
    [InlineData("public void AddLine(string product, int quantity) { } public void AddLine(string product) { }",
        "'Order.AddLine'", "it is overloaded")]
    // An add with no parameters: a row of nothing.
    [InlineData("public void AddLine() { }", "'Order.AddLine'", "'AddLine' takes nothing")]
    // A parameter named as the row's own members.
    [InlineData("public void AddLine(string product, bool removed) { }", "'Order.AddLine'", "its parameter 'removed' takes a name the row keeps for itself")]
    public void Verbs_that_do_not_fit_the_convention_are_RASK328_and_leave_the_form_as_it_was(string verbs, string named, string why)
    {
        var run = Run(Ordered(verbs));

        var forms = run.GeneratedSource("Shop.Order.OperationForms");
        var said = Assert.Single(run.RunResult.Diagnostics, static d => d.Id == "RASK328");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Equal(DiagnosticSeverity.Warning, said.Severity);
        Assert.Contains(named + " does not fit the row convention", said.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Contains(why, said.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.DoesNotContain("LinesVerbRow", forms, StringComparison.Ordinal);
        Assert.DoesNotContain("GeneratedRowVerbs", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void Verbs_that_fit_are_no_RASK328()
    {
        var run = Run(Ordered(Full));

        Assert.DoesNotContain(run.RunResult.Diagnostics, static d => d.Id == "RASK328");
    }

    [Fact]
    public void A_verb_row_says_which_fields_are_fixed_and_whether_it_is_marked_removed()
    {
        var run = Run(Ordered(Full));

        var forms = run.GeneratedSource("Shop.Order.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public sealed class LinesRow : global::Rask.Core.Forms.IUnsetMembers, global::Rask.Core.Forms.IFixedFields", forms, StringComparison.Ordinal);
        Assert.Contains("public bool IsRemoved { get; set; }", forms, StringComparison.Ordinal);
        Assert.Contains("public bool IsFixed(string member) => IsRemoved || (Id is not null && member is \"Product\");", forms, StringComparison.Ordinal);
        Assert.Contains("public bool IsFixed<TValue>(", forms, StringComparison.Ordinal);
        // A row marked removed is made of its id alone, and taken away under its own place.
        Assert.Contains("if (__row.IsRemoved)", forms, StringComparison.Ordinal);
        Assert.Contains("var __removedId = ", forms, StringComparison.Ordinal);
        Assert.Contains("[__i].IsRemoved || __v_Lines[__i].Id is not { } __id", forms, StringComparison.Ordinal);
        Assert.Contains("public void Remove() => (IsRemoved, __Touched) = (true, true);", forms, StringComparison.Ordinal);
        Assert.Contains("public void Undo() => (IsRemoved, __Touched) = (false, true);", forms, StringComparison.Ordinal);
        // A row action is the reader's work: a re-read of the form keeps it.
        Assert.Contains("bool global::Rask.Core.Forms.IRowEdits.HasRowEdits => Lines.__Touched;", forms, StringComparison.Ordinal);
        // The rows are a list of their own, whose Add() appends a blank row.
        Assert.Contains("public sealed class LinesRows : global::System.Collections.ObjectModel.Collection<LinesRow>", forms, StringComparison.Ordinal);
        Assert.Contains("public void Add() => Add(new LinesRow());", forms, StringComparison.Ordinal);
        Assert.Contains("internal bool __Touched => __Changed || global::System.Linq.Enumerable.Any(this, static r => r.__Touched);", forms, StringComparison.Ordinal);
        // Taking a stored row out of the list marks it removed; inserting, setting and clearing are the reader's work too.
        foreach (var overridden in new[] { "InsertItem(int index, LinesRow item)", "RemoveItem(int index)", "SetItem(int index, LinesRow item)", "ClearItems()" })
        {
            Assert.Contains("protected override void " + overridden, forms, StringComparison.Ordinal);
        }

        Assert.Contains("this[index].Remove();", forms, StringComparison.Ordinal);
        // Of reads the rows into the list as they are, which is no change of the reader's.
        Assert.Contains("Lines = new global::Shop.Order.ChangeCustomerRequest.LinesRows([..", forms, StringComparison.Ordinal);
        Assert.Contains("public LinesRows Lines { get; set; } = [];", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void A_change_or_remove_of_another_shape_is_not_taken_and_the_add_still_is()
    {
        // ChangeLine without the id first and RemoveLine of two parameters are no verbs of the list: rows through the add,
        // a moved row refused, a row taken away refused.
        var run = Run(Ordered("""
            public void AddLine(string product, int quantity) => Lines.Add(OrderLine.For(product, quantity));
            public void ChangeLine(int quantity, System.Guid line) { }
            public void RemoveLine(System.Guid line, bool really) { }
            """));

        var forms = run.GeneratedSource("Shop.Order.OperationForms");
        var said = run.RunResult.Diagnostics.Where(static d => d.Id == "RASK328").Select(static d => d.GetMessage(CultureInfo.InvariantCulture)).ToList();

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(said, static m => m.Contains("'Order.ChangeLine'", StringComparison.Ordinal) && m.Contains("id (Guid) first", StringComparison.Ordinal));
        Assert.Contains(said, static m => m.Contains("'Order.RemoveLine'", StringComparison.Ordinal) && m.Contains("id (Guid) alone", StringComparison.Ordinal));
        Assert.Contains("written through <c>AddLine</c>:", Request(forms, "ChangeCustomerRequest"), StringComparison.Ordinal);
        Assert.Contains("GeneratedRowVerbs.Kept(null)", forms, StringComparison.Ordinal);
        // Their own forms still call them; no row does.
        Assert.DoesNotContain("__aggregate.ChangeLine(__id", forms, StringComparison.Ordinal);
        Assert.DoesNotContain("__aggregate.RemoveLine(__child.Id)", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void An_operation_taking_a_parameter_of_the_lists_name_keeps_its_own_member()
    {
        var run = Run(Ordered(Full + "\npublic void Note(string lines) => Customer = lines;"));

        var forms = run.GeneratedSource("Shop.Order.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain("written through", Request(forms, "NoteRequest"), StringComparison.Ordinal);
    }

    [Fact]
    public void An_aggregate_with_no_verbs_list_generates_no_row_verbs()
    {
        var run = Run(Ordered(""));

        var forms = run.GeneratedSource("Shop.Order.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain("GeneratedRowVerbs", forms, StringComparison.Ordinal);
        Assert.DoesNotContain("VerbRow", forms, StringComparison.Ordinal);
    }

    // The request of one operation, nested in the aggregate, cut out of the generated forms.
    private static string Request(string forms, string name)
    {
        forms = forms.ReplaceLineEndings("\n");
        var start = forms.IndexOf("    public sealed class " + name + " : ", StringComparison.Ordinal);
        Assert.True(start >= 0, name + " was not generated:\n" + forms);
        var request = forms[start..];
        return request[..request.IndexOf("\n    }\n", StringComparison.Ordinal)];
    }

    // The input class of one operation's form, cut out of the generated forms.
    private static string Input(string forms, string name)
    {
        forms = forms.ReplaceLineEndings("\n");
        var start = forms.IndexOf("sealed class " + name + "\n", StringComparison.Ordinal);
        Assert.True(start >= 0, name + " was not generated:\n" + forms);
        var input = forms[start..];
        return input[..input.IndexOf("\n}\n", StringComparison.Ordinal)];
    }

    private static string Ordered(string verbs) => $$"""
        using System;
        using Rask.Data;

        namespace Shop
        {
            public sealed partial class Order : Aggregate<Guid>, IVersioned
            {
                public string Customer { get; private set; } = "";
                public HasMany<OrderLine> Lines { get; } = [];

                public void ChangeCustomer(string customer) => Customer = customer;

                {{verbs}}
            }

            public sealed class OrderLine : Entity<Guid>
            {
                public string Product { get; private set; } = "";
                public int Quantity { get; private set; }

                internal static OrderLine For(string product, int quantity) => new() { Product = product, Quantity = quantity };
            }
        }
        """;

    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(
            source,
            [new OperationGenerator(), new ValueObjectFactoryGenerator()],
            "Rask.Data", "Rask.Wire", "Rask.Cqrs", "Rask.Core", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational",
            "Microsoft.AspNetCore.Authorization");
}
