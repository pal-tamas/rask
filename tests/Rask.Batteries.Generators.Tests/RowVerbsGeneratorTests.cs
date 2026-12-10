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
    public void Every_other_operations_form_holds_the_rows_and_calls_the_three_verbs()
    {
        var run = Run(Ordered(Full));

        var forms = run.GeneratedSource("Shop.Order.OperationForms");
        var customer = Input(forms, "OrderChangeCustomerInput");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("written through <c>AddLine</c>, <c>ChangeLine</c> and <c>RemoveLine</c>", customer, StringComparison.Ordinal);
        Assert.Contains("public sealed record LinesVerbRow(string Product, int Quantity, ", forms, StringComparison.Ordinal);
        Assert.Contains("global::Rask.Data.GeneratedRowVerbs.Around<global::Shop.Order>(", forms, StringComparison.Ordinal);
        Assert.Contains("__aggregate.AddLine(__r.Product, __r.Quantity)", forms, StringComparison.Ordinal);
        Assert.Contains("__aggregate.ChangeLine(__id, __r.Quantity)", forms, StringComparison.Ordinal);
        Assert.Contains("__aggregate.RemoveLine(__child.Id)", forms, StringComparison.Ordinal);
        // The product is the add's alone: moved on a stored row, it is refused rather than dropped.
        Assert.Contains("GeneratedRowVerbs.Unchangeable(__at + \".Product\")", forms, StringComparison.Ordinal);
        Assert.DoesNotContain("GeneratedRowVerbs.Kept()", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void The_verbs_own_forms_hold_no_rows()
    {
        var run = Run(Ordered(Full));

        var forms = run.GeneratedSource("Shop.Order.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        foreach (var verb in new[] { "OrderAddLineInput", "OrderChangeLineInput", "OrderRemoveLineInput" })
        {
            Assert.DoesNotContain("written through", Input(forms, verb), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void An_add_alone_refuses_a_changed_row_and_a_row_taken_away()
    {
        var run = Run(Ordered("public void AddLine(string product, int quantity) => Lines.Add(OrderLine.For(product, quantity));"));

        var forms = run.GeneratedSource("Shop.Order.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("written through <c>AddLine</c>:", Input(forms, "OrderChangeCustomerInput"), StringComparison.Ordinal);
        Assert.Contains("GeneratedRowVerbs.Kept()", forms, StringComparison.Ordinal);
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
    [InlineData("public void ChangeLine(System.Guid line, int quantity) { } public void RemoveLine(System.Guid line) { }")]
    // An add taking a value the child holds nothing of: no row could be read off the line.
    [InlineData("public void AddLine(string product, int quantity, string note) { }")]
    // A change taking a value the add does not: a row could not say it.
    [InlineData("public void AddLine(string product, int quantity) { } public void ChangeLine(System.Guid line, decimal quantity) { }")]
    // Two adds: an overload names no verb.
    [InlineData("public void AddLine(string product, int quantity) { } public void AddLine(string product) { }")]
    // An add with no parameters: a row of nothing.
    [InlineData("public void AddLine() { }")]
    public void Verbs_that_do_not_fit_the_convention_leave_the_form_as_it_was(string verbs)
    {
        var run = Run(Ordered(verbs));

        var forms = run.GeneratedSource("Shop.Order.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain("LinesVerbRow", forms, StringComparison.Ordinal);
        Assert.DoesNotContain("GeneratedRowVerbs", forms, StringComparison.Ordinal);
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

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("written through <c>AddLine</c>:", Input(forms, "OrderChangeCustomerInput"), StringComparison.Ordinal);
        Assert.Contains("GeneratedRowVerbs.Kept()", forms, StringComparison.Ordinal);
        // Their own forms still call them; no row does.
        Assert.DoesNotContain("__aggregate.ChangeLine(__id", forms, StringComparison.Ordinal);
        Assert.DoesNotContain("__aggregate.RemoveLine(__child.Id)", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void An_operation_taking_a_parameter_of_the_lists_name_keeps_its_own_field()
    {
        var run = Run(Ordered(Full + "\npublic void Note(string lines) => Customer = lines;"));

        var forms = run.GeneratedSource("Shop.Order.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain("written through", Input(forms, "OrderNoteInput"), StringComparison.Ordinal);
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
