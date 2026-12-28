using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Rask.Core.Forms;
using Rask.Testing;
using Rask.Wire;

namespace Rask.Data.Tests;

using static Rask.Markup;

/// <summary>A place that sells, in one country and one currency: its entries are written by hand and take them as they are.</summary>
public sealed partial class Outlet : Aggregate<Guid>
{
    private Outlet() { } // EF materialization

    public string Name { get; private set; } = "";

    public Country Country { get; private set; } = Country.HU;

    public Currency Currency { get; private set; } = Currency.HUF;

    public Country? BankCountry { get; private set; }

    public static Task<Outlet> Create(string name, Country country, Currency currency, Country? bankCountry = null) =>
        Create<Outlet>(() => new Outlet { Name = name, Country = country, Currency = currency, BankCountry = bankCountry });

    public void Update(string name, Country country, Currency currency, Country? bankCountry = null) =>
        (Name, Country, Currency, BankCountry) = (name, country, currency, bankCountry);

    public static void Configure(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<Outlet> builder) =>
        builder.Property(o => o.Name).HasMaxLength(40);
}

/// <summary>The same place, opened by the generated requests.</summary>
public sealed partial class Franchise : Aggregate<Guid>
{
    private Franchise() { } // EF materialization

    public Country Country { get; private set; } = Country.HU;

    public Currency Currency { get; private set; }

    public static Task<Franchise> Create(CreateRequest r) => Create<Franchise>(r);

    public void Update(UpdateRequest r) => base.Update(r);
}

// A Country and a Currency an entry takes are members of its request: saved, read back, refused as required while they are
// empty, picked in a select, carried by JSON as their codes.
public sealed class IsoCodeRequestTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_request_of_a_written_create_saves_the_country_and_the_currency()
    {
        await using var database = await StartDatabaseAsync();

        var outlet = await Outlet.Create(new() { Name = "Tea", Country = Country.AT, Currency = Currency.EUR }, Token);

        var stored = (await database.Load<Outlet>(outlet.Id, Token))!;
        Assert.Equal((Country.AT, Currency.EUR, null), (stored.Country, stored.Currency, stored.BankCountry));
    }

    [Fact]
    public async Task One_left_empty_is_refused_as_required_under_its_name_and_an_optional_one_is_not()
    {
        await using var database = await StartDatabaseAsync();
        var request = new Outlet.CreateRequest { Name = "Tea", Currency = Currency.EUR };   // held, as a page's is

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Outlet.Create(request, Token));

        var failure = Assert.Single(refused.Failures);
        Assert.Equal(["Country"], failure.Fields);
        Assert.Equal(Rules.Required, failure.Message);
    }

    [Fact]
    public async Task An_update_request_is_filled_from_what_is_stored_and_saves_what_is_changed()
    {
        await using var database = await StartDatabaseAsync();
        var outlet = await Outlet.Create("Tea", Country.AT, Currency.EUR, Country.DE);

        var request = await Outlet.UpdateRequest.Of(outlet.Id, Token);
        var read = (request.Country, request.Currency, request.BankCountry);
        (request.Country, request.BankCountry) = (Country.HU, null);
        await Outlet.Update(outlet.Id, request, Token);

        var stored = (await database.Load<Outlet>(outlet.Id, Token))!;
        Assert.Equal((Country.AT, Currency.EUR, Country.DE), read);
        Assert.Equal((Country.HU, Currency.EUR, null), (stored.Country, stored.Currency, stored.BankCountry));
    }

    [Fact]
    public async Task The_generated_requests_hold_them_and_an_update_keeps_the_one_it_does_not_say()
    {
        await using var database = await StartDatabaseAsync();
        var franchise = await Franchise.Create(new() { Currency = Currency.EUR }, Token);

        await Franchise.Update(franchise.Id, new() { Country = Country.AT }, Token);
        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Franchise.Update(franchise.Id, new() { Currency = null }, Token));

        var stored = (await database.Load<Franchise>(franchise.Id, Token))!;
        Assert.Equal((Country.HU, Currency.EUR), (franchise.Country, franchise.Currency));
        Assert.Equal((Country.AT, Currency.EUR), (stored.Country, stored.Currency));
        Assert.Equal(["Currency"], Assert.Single(refused.Failures).Fields);
    }

    [Fact]
    public async Task The_generated_form_of_a_written_update_reads_and_submits_them()
    {
        await using var database = await StartDatabaseAsync();
        var outlet = await Outlet.Create("Tea", Country.AT, Currency.EUR);
        var form = Form.For(Outlet.Update, outlet.Id);

        var input = (await form.Read(Token))!;
        var read = (input.Country, input.Currency);
        input.Currency = Currency.HUF;
        await form.Submit(input, Token);

        Assert.Equal((Country.AT, Currency.EUR), read);
        Assert.Equal(Currency.HUF, (await database.Load<Outlet>(outlet.Id, Token))!.Currency);
    }

    [Fact]
    public async Task A_select_bound_to_one_shows_it_and_writes_the_one_picked()
    {
        var request = new Outlet.CreateRequest { Country = Country.AT };
        var page = Rendered.Render(() => Select.Bind(() => request.Country)[
            Option.Value("")["–"], Option.Value("AT")["Austria"], Option.Value("DE")["Germany"]]);

        var shown = page.On("option[selected]").Element.Attribute("value");
        await page.On("select").Change("DE");
        var picked = request.Country;
        await page.On("select").Change("");

        Assert.Equal("AT", shown);
        Assert.Equal(Country.DE, picked);
        Assert.Null(request.Country);
    }

    [Fact]
    public void JSON_carries_them_as_their_codes()
    {
        var request = JsonSerializer.Deserialize<Outlet.CreateRequest>("""{ "Name": "Tea", "Country": "AT", "Currency": "EUR", "BankCountry": null }""")!;

        var written = JsonSerializer.Serialize(request);

        Assert.Equal((Country.AT, Currency.EUR, null), (request.Country, request.Currency, request.BankCountry));
        Assert.Contains("\"Country\":\"AT\",\"Currency\":\"EUR\"", written, StringComparison.Ordinal);
    }

    private Task<TestDatabase> StartDatabaseAsync() => TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
