using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests;

/// <summary>An aggregate holding money every way Rask stores it.</summary>
public sealed class Ledger : Aggregate<int>, IUpdatable, IDeletable
{
    private static readonly VatRate Standard = VatRate.Create(27m);

    private Ledger() { }

    /// <summary>A price in the invoice's currency: six columns.</summary>
    public Pricing Supplier { get; private set; } = Pricing.FromGross(Money.Zero(Currency.HUF), Standard, 0m);

    /// <summary>Money of any currency: two columns.</summary>
    public Money Price { get; private set; } = Money.Zero(Currency.HUF);

    /// <summary>Money always in euros: one column.</summary>
    public Money? TotalEur { get; private set; }

    public Country Country { get; private set; } = Country.HU;

    public static Ledger Of(Money gross, decimal litres, Country country, decimal? euros = null) =>
        new()
        {
            Supplier = Pricing.FromGross(gross, Standard, litres),
            Price = gross,
            TotalEur = euros is { } amount ? new Money(amount, Currency.EUR) : null,
            Country = country,
        };

    public void Total(Money euros) => TotalEur = euros;

    public static void Configure(EntityTypeBuilder<Ledger> builder)
    {
        builder.ToTable("Ledgers");
        builder.Money(l => l.TotalEur, Currency.EUR);
    }
}

/// <summary>Money, a price, a currency and a country in their columns, and read by a query as those columns.</summary>
public sealed class MoneyMappingTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task A_price_is_six_columns_money_two_and_money_of_one_currency_one()
    {
        await using var database = await StartDatabaseAsync();

        var columns = ColumnsOf(database.Context, "Ledgers");

        Assert.Equal(
            [
                "country TEXT NOT NULL", "id INTEGER NOT NULL", "price_amount TEXT NOT NULL", "price_currency TEXT NOT NULL",
                "supplier_currency TEXT NOT NULL", "supplier_gross TEXT NOT NULL", "supplier_gross_unit TEXT NOT NULL",
                "supplier_net TEXT NOT NULL", "supplier_net_unit TEXT NOT NULL", "supplier_vat TEXT NOT NULL",
                "total_eur TEXT NULL",
            ],
            columns.Where(c => !c.StartsWith("created_", StringComparison.Ordinal) && !c.StartsWith("updated_", StringComparison.Ordinal)
                                                                                    && !c.StartsWith("deleted_", StringComparison.Ordinal)
                                                                                    && !c.StartsWith("version", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_currency_is_three_letters_a_country_two_and_an_amount_twenty_eight_digits_nine_after_the_point()
    {
        await using var database = await StartDatabaseAsync();
        var ledger = database.Context.Model.FindEntityType(typeof(Ledger))!;

        var supplier = ledger.FindComplexProperty(nameof(Ledger.Supplier))!.ComplexType;
        var (currency, gross, country) = (supplier.FindProperty(nameof(Pricing.Currency))!, supplier.FindProperty(nameof(Pricing.Gross))!,
            ledger.FindProperty(nameof(Ledger.Country))!);

        Assert.Equal((3, true, false), (currency.GetMaxLength(), currency.IsFixedLength(), currency.IsUnicode()));
        Assert.Equal((2, true), (country.GetMaxLength(), country.IsFixedLength()));
        Assert.Equal((28, 9), (gross.GetPrecision(), gross.GetScale()));
        Assert.Equal((28, 9), (ledger.FindProperty(nameof(Ledger.TotalEur))!.GetPrecision(), ledger.FindProperty(nameof(Ledger.TotalEur))!.GetScale()));
    }

    [Fact]
    public async Task Money_a_price_and_a_country_are_saved_and_read_back_in_their_currency()
    {
        await using var database = await StartDatabaseAsync();
        var ledger = Ledger.Of(new Money(121.46m, Currency.EUR), 2m, Country.AT, euros: 99.5m);
        await ledger.Save(cancellationToken: TestContext.Current.CancellationToken);

        var stored = (await database.Load<Ledger>(ledger.Id, TestContext.Current.CancellationToken))!;

        Assert.Equal(ledger.Supplier, stored.Supplier);
        Assert.Equal((Currency.EUR, Currency.EUR), (stored.Supplier.Vat.Currency, stored.Supplier.GrossUnit.Currency));
        Assert.Equal(new Money(121.46m, Currency.EUR), stored.Price);
        Assert.Equal(new Money(99.5m, Currency.EUR), stored.TotalEur);
        Assert.Equal(Country.AT, stored.Country);
    }

    [Fact]
    public async Task A_query_reads_an_amount_of_a_price_as_its_column()
    {
        await using var database = await StartDatabaseAsync();
        await Ledger.Of(new Money(1270m, Currency.HUF), 10m, Country.HU).Save(cancellationToken: TestContext.Current.CancellationToken);
        await Ledger.Of(new Money(127m, Currency.EUR), 1m, Country.AT).Save(cancellationToken: TestContext.Current.CancellationToken);

        var forints = await database.Context.Set<Ledger>()
            .Where(l => l.Supplier.Currency == Currency.HUF && l.Supplier.Vat.Amount > 100m)
            .Select(l => l.Supplier.Vat.Amount)
            .ToListAsync(TestContext.Current.CancellationToken);
        var euros = await Ledger.Where(l => l.Supplier.Currency == Currency.EUR).Select(l => l.Supplier.Net);

        Assert.Equal([270m], forints);
        Assert.Equal([new Money(100m, Currency.EUR)], euros);
    }

    [Fact]
    public async Task Money_of_another_currency_in_a_one_currency_column_is_refused_before_it_is_written()
    {
        await using var database = await StartDatabaseAsync();
        var ledger = Ledger.Of(new Money(1m, Currency.HUF), 1m, Country.HU);
        ledger.Total(new Money(5m, Currency.HUF));

        var refused = await Record.ExceptionAsync(() => ledger.Save(cancellationToken: TestContext.Current.CancellationToken));

        Assert.IsType<CurrencyMismatch>(refused?.GetBaseException());
        Assert.Empty(await database.Context.Set<Ledger>().ToListAsync(TestContext.Current.CancellationToken));
    }

    private static List<string> ColumnsOf(DbContext context, string table) =>
        [.. context.GetService<IDesignTimeModel>().Model.GetRelationalModel().Tables
            .Single(t => t.Name == table).Columns
            .OrderBy(c => c.Name, StringComparer.Ordinal)
            .Select(c => $"{c.Name} {c.StoreType} {(c.IsNullable ? "NULL" : "NOT NULL")}")];

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
