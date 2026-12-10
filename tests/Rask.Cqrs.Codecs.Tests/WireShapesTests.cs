using static Rask.Cqrs.Codecs.Tests.CodecWire;

namespace Rask.Cqrs.Codecs.Tests;

// Every kind of value a frozen call may carry, through the codec both hosts run: whole, empty, and refused.
public sealed class WireShapesTests
{
    private static Quote Sample() =>
        new(
            new Money(1270.5m, Currency.HUF),
            null,
            Currency.EUR,
            Country.HU,
            Pricing.FromGross(new Money(1270m, Currency.HUF), VatRate.Create(27m), 10m),
            new DateRange(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31)),
            Refund.Create(new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 1)),
            Contact.Create("ada@example.com"),
            Pieces.Create(0),
            DueOn.Create(new DateOnly(2026, 12, 31)),
            new CrewMember { Name = "Ada", Age = 36 });

    [Fact]
    public void A_message_of_money_pricing_currency_country_ranges_and_values_survives_the_round_trip()
    {
        var original = Sample();

        var round = RoundTrip(original);

        Assert.Equal(original.Price, round.Price);
        Assert.Null(round.Discount);
        Assert.Equal(original.Currency, round.Currency);
        Assert.Equal(original.Country, round.Country);
        Assert.Equal(original.Total, round.Total);
        Assert.Equal(original.Period, round.Period);
        Assert.Equal(original.Refund, round.Refund);
        Assert.Equal(original.Contact, round.Contact);
        Assert.Equal(original.Pieces, round.Pieces);
        Assert.Equal(original.Due, round.Due);
        Assert.Equal("Ada", round.Member.Name);
        Assert.Equal(36, round.Member.Age);
    }

    [Fact]
    public void A_currency_and_a_country_travel_as_their_code_and_a_price_as_its_four_amounts()
    {
        var json = Write(Sample());

        Assert.Contains("\"currency\":\"EUR\"", json, StringComparison.Ordinal);
        Assert.Contains("\"country\":\"HU\"", json, StringComparison.Ordinal);
        Assert.Contains("\"grossUnit\":", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"vat\":", json, StringComparison.Ordinal);
    }

    [Fact]
    public void A_money_with_a_discount_keeps_it_and_the_amount_exactly_as_given()
    {
        var original = Sample() with { Discount = new Money(0.005m, Currency.JPY) };

        var round = RoundTrip(original);

        Assert.Equal(original.Discount, round.Discount);
        Assert.Equal(0.005m, round.Discount!.Amount);
    }

    [Fact]
    public void A_code_that_names_no_currency_is_refused_under_the_member_that_carried_it()
    {
        var json = Write(Sample()).Replace("\"currency\":\"EUR\"", "\"currency\":\"XXX\"", StringComparison.Ordinal);

        var refused = Assert.ThrowsAny<UnprocessableContent>(() => Read(Contract<Quote>(), json, []));

        Assert.Contains("Currency", refused.Errors.Keys);
    }

    [Fact]
    public void A_code_that_names_no_country_is_refused_under_the_member_that_carried_it()
    {
        var json = Write(Sample()).Replace("\"country\":\"HU\"", "\"country\":\"ZZ\"", StringComparison.Ordinal);

        var refused = Assert.ThrowsAny<UnprocessableContent>(() => Read(Contract<Quote>(), json, []));

        Assert.Contains("Country", refused.Errors.Keys);
    }

    [Fact]
    public void A_currency_in_lower_case_is_read_as_the_currency_it_names()
    {
        var json = Write(Sample()).Replace("\"currency\":\"EUR\"", "\"currency\":\"eur\"", StringComparison.Ordinal);

        var read = (Quote)Read(Contract<Quote>(), json, []);

        Assert.Equal(Currency.EUR, read.Currency);
    }

    [Fact]
    public void A_price_sent_as_null_is_refused_as_required()
    {
        const string json = """{"total":null}""";

        var refused = Assert.ThrowsAny<UnprocessableContent>(() => Read(Contract<Charge>(), json, []));

        Assert.Contains("Total", refused.Errors.Keys);
    }

    [Fact]
    public void A_pricing_of_amounts_in_two_currencies_is_refused_as_a_conflict()
    {
        const string json = """{"total":{"gross":{"amount":10,"currency":"EUR"},"net":{"amount":8,"currency":"HUF"},"grossUnit":{"amount":1,"currency":"EUR"},"netUnit":{"amount":1,"currency":"EUR"}}}""";

        Assert.ThrowsAny<Conflict>(() => Read(Contract<Charge>(), json, []));
    }

    [Fact]
    public void A_pricing_restored_from_its_amounts_works_its_vat_out_as_the_gross_less_the_net()
    {
        var original = new Charge(Pricing.FromGross(new Money(1270m, Currency.HUF), VatRate.Create(27m), 0m));

        var round = RoundTrip(original);

        Assert.Equal(original.Total.Vat, round.Total.Vat);
        Assert.Equal(Currency.HUF, round.Total.Currency);
        Assert.Equal(0m, round.Total.GrossUnit.Amount);
    }

    [Fact]
    public void A_date_range_ending_before_it_starts_is_refused_under_its_end()
    {
        var json = Write(Sample()).Replace("\"from\":\"2026-01-01\",\"to\":\"2026-01-31\"", "\"from\":\"2026-02-01\",\"to\":\"2026-01-31\"", StringComparison.Ordinal);

        var refused = Assert.ThrowsAny<UnprocessableContent>(() => Read(Contract<Quote>(), json, []));

        Assert.Contains(refused.Errors.Keys, static key => key.StartsWith("Period", StringComparison.Ordinal));
    }

    [Fact]
    public void A_one_day_date_range_is_the_boundary_and_is_kept()
    {
        var original = Sample();

        var round = RoundTrip(original);

        Assert.Equal(round.Refund.From, round.Refund.To);
    }

    [Fact]
    public void An_email_that_is_no_address_and_a_negative_count_are_refused_together()
    {
        var json = Write(Sample()).Replace("ada@example.com", "nobody", StringComparison.Ordinal).Replace("\"pieces\":0", "\"pieces\":-1", StringComparison.Ordinal);

        var refused = Assert.ThrowsAny<UnprocessableContent>(() => Read(Contract<Quote>(), json, []));

        Assert.Equal(["Contact", "Pieces"], refused.Errors.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void A_property_the_receiver_does_not_know_is_skipped_and_the_plain_class_is_still_set()
    {
        var json = Write(Sample()).Replace("\"member\":{", "\"member\":{\"nickname\":\"A\",", StringComparison.Ordinal);

        var read = (Quote)Read(Contract<Quote>(), json, []);

        Assert.Equal("Ada", read.Member.Name);
    }

    private static Itinerary Trip(bool spare) =>
        new(
            (7, "Depot"),
            [(1, 2), (3, 4)],
            new Dictionary<string, (int, int)> { ["night"] = (22, 6) },
            (DriverName.Create("ABC"), 3),
            spare ? (9, 10) : null);

    [Fact]
    public void A_tuple_a_list_of_tuples_and_a_map_of_tuples_survive_the_round_trip()
    {
        var original = Trip(spare: true);

        var round = RoundTrip(original);

        Assert.Equal(original.Start, round.Start);
        Assert.Equal(original.Legs, round.Legs);
        Assert.Equal(original.Windows["night"], round.Windows["night"]);
        Assert.Equal(original.Crew, round.Crew);
        Assert.Equal((9, 10), round.Spare);
    }

    [Fact]
    public void A_tuple_travels_as_an_object_of_item1_to_itemN_whatever_its_elements_are_called()
    {
        var json = Write(Trip(spare: false));

        Assert.Contains("\"start\":{\"item1\":7,\"item2\":\"Depot\"}", json, StringComparison.Ordinal);
        Assert.Contains("\"legs\":[{\"item1\":1,\"item2\":2},{\"item1\":3,\"item2\":4}]", json, StringComparison.Ordinal);
        Assert.Contains("\"crew\":{\"item1\":\"ABC\",\"item2\":3}", json, StringComparison.Ordinal);
        Assert.Contains("\"spare\":null", json, StringComparison.Ordinal);
    }

    [Fact]
    public void A_tuple_holding_a_value_the_rules_refuse_is_refused_under_the_tuple_and_its_item()
    {
        var json = Write(Trip(spare: false)).Replace("\"item1\":\"ABC\"", "\"item1\":\"far too long a name\"", StringComparison.Ordinal);

        var refused = Assert.ThrowsAny<UnprocessableContent>(() => Read(Contract<Itinerary>(), json, []));

        Assert.Equal(["Crew.Item1"], refused.Errors.Keys);
    }

    [Fact]
    public void A_tuple_missing_an_item_reads_the_default_of_it()
    {
        var json = Write(Trip(spare: false)).Replace("\"start\":{\"item1\":7,\"item2\":\"Depot\"}", "\"start\":{\"item1\":7}", StringComparison.Ordinal);

        var read = (Itinerary)Read(Contract<Itinerary>(), json, []);

        Assert.Equal(7, read.Start.Stop);
    }

    private static Grid Cells()
    {
        var byName = new System.Collections.Concurrent.ConcurrentDictionary<DriverName, int>();
        byName[DriverName.Create("XYZ")] = 9;

        return new(
            new Dictionary<(int, int), string> { [(1, 2)] = "a", [(3, 4)] = "b" },
            new Dictionary<int, string> { [1] = "one" },
            new Dictionary<VehicleId, DriverName> { [new VehicleId(5)] = DriverName.Create("ABC") },
            byName,
            new Dictionary<Gear, string> { [Gear.High] = "fast" },
            new Dictionary<string, int> { ["a"] = 1 });
    }

    [Fact]
    public void A_map_keyed_by_a_tuple_an_int_a_typed_id_a_value_object_or_an_enum_survives_the_round_trip()
    {
        var original = Cells();

        var round = RoundTrip(original);

        Assert.Equal("a", round.ByTuple[(1, 2)]);
        Assert.Equal("b", round.ByTuple[(3, 4)]);
        Assert.Equal("one", round.ByInt[1]);
        Assert.Equal(DriverName.Create("ABC"), round.ByVehicle[new VehicleId(5)]);
        Assert.Equal(9, round.ByName[DriverName.Create("XYZ")]);
        Assert.Equal("fast", round.ByGear[Gear.High]);
        Assert.Equal(1, round.ByString["a"]);
    }

    [Fact]
    public void A_map_with_a_key_that_is_not_a_string_is_an_array_of_pairs_and_a_string_key_stays_an_object()
    {
        var json = Write(Cells());

        Assert.Contains("\"byInt\":[{\"key\":1,\"value\":\"one\"}]", json, StringComparison.Ordinal);
        Assert.Contains("\"byTuple\":[{\"key\":{\"item1\":1,\"item2\":2},\"value\":\"a\"}", json, StringComparison.Ordinal);
        Assert.Contains("\"byGear\":[{\"key\":1,\"value\":\"fast\"}]", json, StringComparison.Ordinal);
        Assert.Contains("\"byString\":{\"a\":1}", json, StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_map_keyed_by_an_int_is_an_empty_array_and_reads_back_empty()
    {
        var original = Cells() with { ByInt = new Dictionary<int, string>() };

        var round = RoundTrip(original);

        Assert.Empty(round.ByInt);
        Assert.Contains("\"byInt\":[]", Write(original), StringComparison.Ordinal);
    }

    [Fact]
    public void A_key_the_rules_refuse_is_refused_under_the_map_and_its_position()
    {
        var json = Write(Cells()).Replace("\"key\":\"XYZ\"", "\"key\":\"far too long a name\"", StringComparison.Ordinal);

        var refused = Assert.ThrowsAny<UnprocessableContent>(() => Read(Contract<Grid>(), json, []));

        Assert.Equal(["ByName[0].Key"], refused.Errors.Keys);
    }

    [Fact]
    public void Two_pairs_with_one_key_keep_the_last_and_an_unknown_member_of_a_pair_is_skipped()
    {
        var json = Write(Cells()).Replace(
            "\"byInt\":[{\"key\":1,\"value\":\"one\"}]",
            "\"byInt\":[{\"key\":1,\"value\":\"one\"},{\"key\":1,\"extra\":true,\"value\":\"two\"}]",
            StringComparison.Ordinal);

        var read = (Grid)Read(Contract<Grid>(), json, []);

        Assert.Equal("two", read.ByInt[1]);
    }
}
