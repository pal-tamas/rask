using Microsoft.CodeAnalysis;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     <c>public ReferencesMany&lt;Card&gt; Cards { get; } = [];</c>: the row type and the hidden navigation generated into the
///     aggregate, its registration, the target's typed id converting to a reference, and the declarations that cannot be a
///     set (RASK194).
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

    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(
            source,
            [new ReferencesGenerator(), new ReferencesManyGenerator(), new ModelInputGenerator(), new ModelRegistryGenerator(), new ReadModelGenerator()],
            "Rask.Data",
            "Rask.Cqrs",
            "Microsoft.EntityFrameworkCore");

    private static IEnumerable<string> Rask194(GeneratorRun run) =>
        run.Diagnostics.Where(static d => d.Id == "RASK194").Select(static d => d.GetMessage(System.Globalization.CultureInfo.InvariantCulture));

    [Fact]
    public void A_set_compiles_with_a_typed_id_added_checked_and_set()
    {
        var run = Run(Report);

        var errors = run.GeneratedCompileErrors();

        Assert.Empty(errors);
        Assert.Empty(Rask194(run));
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
    public void A_set_Rask_cannot_map_is_RASK194_saying_why(string declaration, string reason)
    {
        var run = Run(Cards + declaration);

        var messages = Rask194(run).ToList();

        Assert.Contains(messages, m => m.Contains(reason, StringComparison.Ordinal));
        Assert.False(run.HasGeneratedSource("Fuel.Report.ReferencesMany"));
    }
}
