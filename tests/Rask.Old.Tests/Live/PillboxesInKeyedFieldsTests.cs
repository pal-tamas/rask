using Rask.Core;
using Rask.Core.Globalization;
using Rask.TestSupport;
using Rendered = Rask.Testing.Rendered;

#pragma warning disable RASK014 // the test owns the root it re-renders; there is no parent to build it

namespace Rask.OldTests.Live;

using static Rask.Markup;

/// <summary>
///     Two pillboxes of rows on one form, each keeping its own rows however often the form draws. The rows one
///     <c>.Choices(…)</c> made were instances the page handed to the next picker's rows as it drew again, while the first
///     still showed them: with ids of two types the form threw, with ids of one type a list showed the other's rows.
/// </summary>
public sealed partial class PillboxesInKeyedFieldsTests : IDisposable
{
    // An app that configured no languages: with some, a component that writes a text of the catalog reads the reader's
    // and is drawn at every render, which hides what one that keeps its render goes on holding.
    private readonly IDisposable _oneLanguage = RaskCulture.UseInFlow(enabled: false);

    public void Dispose() => _oneLanguage.Dispose();

    private readonly record struct CountryId(int Value);

    private readonly record struct CurrencyId(int Value);

    private sealed class Trip
    {
        public List<CountryId> Countries { get; set; } = [];

        public List<CurrencyId> Currencies { get; set; } = [];

        public List<int> Drivers { get; set; } = [];

        public List<int> Trucks { get; set; } = [];
    }

    private static readonly Ui.Choice<CountryId>[] Countries = [new(new(1), "Austria"), new(new(2), "Hungary")];

    private static readonly Ui.Choice<CurrencyId>[] Currencies = [new(new(1), "Euro"), new(new(2), "Forint")];

    private static readonly Ui.Choice<int>[] Trucks = [new(1, "MAN"), new(2, "Volvo")];

    [Fact]
    public void Two_pillboxes_of_two_id_types_in_keyed_fields_draw_again_and_again()
    {
        var trip = new Trip();
        var page = Rendered.Render(() => Form.Model(trip)[
            Ui.Field.Key("a")[Ui.Label["Countries"], Ui.Pillbox.Bind(() => trip.Countries).Choices(Countries)],
            Ui.Field.Key("b")[Ui.Label["Currencies"], Ui.Pillbox.Bind(() => trip.Currencies).Choices(Currencies)]
        ]);

        page.Render();
        page.Render();

        Assert.Equal(["Austria", "Hungary", "Euro", "Forint"], Rows(page));
    }

    [Fact]
    public void Two_pillboxes_of_one_id_type_in_keyed_fields_each_keep_their_own_rows()
    {
        var trip = new Trip();
        var page = Rendered.Render(() => Form.Model(trip)[
            Ui.Field.Key("a")[Ui.Label["Drivers"], Ui.Pillbox.Bind(() => trip.Drivers).Choices([new(1, "Ada"), new(2, "Grace")])],
            Ui.Field.Key("b")[Ui.Label["Trucks"], Ui.Pillbox.Bind(() => trip.Trucks).Choices(Trucks)]
        ]);

        page.Render();
        page.Render();

        Assert.Equal(["Ada", "Grace", "MAN", "Volvo"], Rows(page));
    }

    [Fact]
    public void A_pillbox_without_a_key_keeps_its_rows_when_the_list_before_it_grows()
    {
        var trip = new Trip();
        List<Ui.Choice<int>> drivers = [new(1, "Ada")];
        var page = Rendered.Render(() => Form.Model(trip)[
            Ui.Field[Ui.Label["Drivers"], Ui.Pillbox.Bind(() => trip.Drivers).Choices(drivers)],
            Ui.Field[Ui.Label["Trucks"], Ui.Pillbox.Bind(() => trip.Trucks).Choices(Trucks)]
        ]);

        drivers.Add(new(2, "Grace"));
        page.Render();
        page.Render();

        Assert.Equal(["Ada", "Grace", "MAN", "Volvo"], Rows(page));
    }

    [Fact]
    public void In_a_live_session_two_pillboxes_in_keyed_fields_draw_again_and_again()
    {
        var trip = new Trip();
        using var session = new OlderPage(new StubComponent(() => Form.Model(trip)[
            Ui.Field.Key("a")[Ui.Label["Countries"], Ui.Pillbox.Bind(() => trip.Countries).Choices(Countries)],
            Ui.Field.Key("b")[Ui.Label["Currencies"], Ui.Pillbox.Bind(() => trip.Currencies).Choices(Currencies)]
        ]));

        session.Rerender();
        var drawn = session.Rerender();

        Assert.Contains("Forint", drawn, StringComparison.Ordinal);
        Assert.Contains("Austria", drawn, StringComparison.Ordinal);
    }

    private static string[] Rows(Rendered page) =>
        [.. page.FindAll("[role=\"option\"]").Select(row => row.Attribute("data-rask-list-says") ?? row.TextContent.Trim())];
}
