using Microsoft.CodeAnalysis;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     <c>public ReferencesMany&lt;Card&gt; Cards { get; } = [];</c>: the row type and the hidden navigation generated into the
///     aggregate, its registration, the target's typed id converting to a reference, and the declarations that cannot be a
///     set (RASK376).
/// </summary>
public class ReferencesManyGeneratorTests
{
    private const string Cards = """
        using System;
        using System.Collections.Generic;
        using Rask.Data;
        namespace Fuel;

        public readonly partial record struct CardId(int Value);

        public sealed class Card : Aggregate<CardId>
        {
            public string Name { get; private set; } = "";
        }

        public sealed class Currency : Aggregate<int>
        {
            public string Code { get; private set; } = "";
        }
        """;

    private const string Report = Cards + """
        public sealed partial class Report : Aggregate<int>
        {
            public ReferencesMany<Card> Cards { get; } = [];

            public ReferencesMany<Currency> IssuerCurrencies { get; } = [];

            public ReferencesMany<Currency> SupplierCurrencies { get; } = [];

            public bool Watch(CardId card) => Cards.Add(card);

            public bool Watches(CardId card) => Cards.Contains(card);

            public void Cover(IReadOnlyList<CardId> cards) => Cards.Set(cards);
        }
        """;

    private const string Opened = """
        using System;
        using System.Threading.Tasks;
        using Rask.Data;
        namespace Fuel
        {
            public readonly partial record struct CardId(int Value);

            public sealed class Card : Aggregate<CardId>
            {
                private Card() { }
                public string Name { get; private set; } = "";
            }

            public sealed partial class Report : Aggregate<int>
            {
                private Report() { }
                public string Title { get; private set; } = "";
                public ReferencesMany<Card> Cards { get; } = [];

                public static Task<Report> Create(CreateRequest r) => Create<Report>(r);

                public void Update(UpdateRequest r) => base.Update(r);
            }
        }
        """;

    private static GeneratorRun RunWrites(string source) =>
        GeneratorHarness.Run(
            source,
            [new OperationGenerator(), new ReferencesGenerator(), new ReferencesManyGenerator(), new ValueObjectFactoryGenerator()],
            "Rask.Data", "Rask.Wire", "Rask.Cqrs", "Rask.Core", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational");

    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(
            source,
            [new ReferencesGenerator(), new ReferencesManyGenerator(), new ModelInputGenerator(), new ModelRegistryGenerator(), new ReadModelGenerator()],
            "Rask.Data",
            "Rask.Cqrs",
            "Microsoft.EntityFrameworkCore");

    private static IEnumerable<string> Rask376(GeneratorRun run) =>
        run.Diagnostics.Where(static d => d.Id == "RASK376").Select(static d => d.GetMessage(System.Globalization.CultureInfo.InvariantCulture));

    [Fact]
    public void A_set_compiles_with_a_typed_id_added_checked_and_set()
    {
        var run = Run(Report);

        var errors = run.GeneratedCompileErrors();

        Assert.Empty(errors);
        Assert.Empty(Rask376(run));
    }

    [Fact]
    public void Each_set_gets_a_row_type_a_hidden_navigation_and_a_registration_with_both_key_types()
    {
        var generated = Run(Report).GeneratedSource("Fuel.Report.ReferencesMany").ReplaceLineEndings("\n");

        Assert.Contains("partial class Report", generated, StringComparison.Ordinal);
        Assert.Contains("internal sealed class __CardsRow : global::Rask.Data.ReferenceRow<global::Fuel.Card>;", generated, StringComparison.Ordinal);
        Assert.Contains("private global::System.Collections.Generic.ICollection<global::Rask.Data.ReferenceRow<global::Fuel.Card>> __CardsRows => Cards.Rows(static () => new __CardsRow());", generated, StringComparison.Ordinal);
        Assert.Contains(
            "global::Rask.Data.ConventionRegistry.DeclareReferencesMany<global::Fuel.Report, global::Fuel.Card, global::Fuel.Report.__CardsRow, int, global::Fuel.CardId>(\n            \"Cards\", \"__CardsRows\",",
            generated,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Two_sets_of_one_target_get_a_row_type_each()
    {
        var generated = Run(Report).GeneratedSource("Fuel.Report.ReferencesMany");

        Assert.Contains("class __IssuerCurrenciesRow : global::Rask.Data.ReferenceRow<global::Fuel.Currency>", generated, StringComparison.Ordinal);
        Assert.Contains("class __SupplierCurrenciesRow : global::Rask.Data.ReferenceRow<global::Fuel.Currency>", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void The_target_of_a_set_alone_gets_its_typed_id_s_conversion()
    {
        var generated = Run(Report).GeneratedSource("Fuel.Card.References");

        Assert.Contains("public static implicit operator global::Rask.Data.References<global::Fuel.Card>(CardId id)", generated, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public sealed class Report : Aggregate<int> { public ReferencesMany<Card> Cards { get; } = []; }", "is not partial")]
    [InlineData("public sealed partial class Report : Aggregate<int> { public ReferencesMany<Card> Cards { get; set; } = []; }", "is declared one way")]
    [InlineData("public sealed partial class Report : Aggregate<int> { public ReferencesMany<Card> Cards { get; } }", "is declared one way")]
    [InlineData("public sealed partial class Line : Entity<int> { public ReferencesMany<Card> Cards { get; } = []; }", "is no aggregate, and only an aggregate holds")]
    [InlineData("public sealed partial class Report : Aggregate<int> { public ReferencesMany<Line> Lines { get; } = []; } public sealed class Line : Entity<int> { }", "'Line' is no aggregate")]
    [InlineData("public sealed partial class Report : Aggregate<int> { public ReferencesMany<Pair> Pairs { get; } = []; } public sealed class Pair : Aggregate<(int Left, int Right)> { }", "'Pair' is keyed by several columns")]
    [InlineData("public sealed partial class Report : Aggregate<int> { public ReferencesMany<Shop> Shops { get; } = []; } public sealed class Shop : Aggregate<int>, ITenant { }", "'Shop' is the tenant")]
    public void A_set_Rask_cannot_map_is_RASK376_saying_why(string declaration, string reason)
    {
        var run = Run(Cards + declaration);

        var refusals = run.Diagnostics.Where(static d => d.Id == "RASK376").ToList();
        var messages = Rask376(run).ToList();

        Assert.Contains(messages, m => m.Contains(reason, StringComparison.Ordinal));
        Assert.All(messages, static m => Assert.Contains("cannot be a ReferencesMany:", m, StringComparison.Ordinal));
        Assert.All(refusals, static d => Assert.Equal(DiagnosticSeverity.Error, d.Severity));
        Assert.DoesNotContain(run.Diagnostics, static d => d.Id == "RASK194");
        Assert.False(run.HasGeneratedSource("Fuel.Report.ReferencesMany"));
    }

    [Fact]
    public void The_generated_requests_carry_the_set_as_its_ids_and_write_it_as_the_difference()
    {
        var run = RunWrites(Opened);

        var generated = run.GeneratedSource("Fuel.Report.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("global::System.Collections.Generic.IReadOnlyList<global::Fuel.CardId>? cards = default", generated, StringComparison.Ordinal);
        Assert.Contains("if (cards is not null) { __made.Cards.Set(cards); }", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void The_form_over_the_requests_holds_the_set_as_a_list_of_ids_filled_from_the_aggregate()
    {
        var run = RunWrites(Opened);

        var forms = run.GeneratedSource("Fuel.Report.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("global::System.Collections.Generic.List<global::Fuel.CardId> Cards", forms, StringComparison.Ordinal);
        Assert.Contains("(global::Fuel.CardId)__c.Key!", forms, StringComparison.Ordinal);
    }
}
