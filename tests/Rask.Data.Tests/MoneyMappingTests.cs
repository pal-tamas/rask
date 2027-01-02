using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// A namespace of its own, so Rask's Money is named here over the test project's own (GeneratedModelTests).
namespace Rask.Data.Tests.Monies;

using Money = Rask.Values.Money;

/// <summary>An aggregate holding money every way Rask stores it.</summary>
public sealed class Till : Aggregate<int>
{
    private static readonly VatRate Standard = VatRate.Create(27m);

    private Till() { }

    /// <summary>A price in the invoice's currency: six columns.</summary>
    public Pricing Supplier { get; private set; } = Pricing.FromGross(Money.Zero(Currency.HUF), Standard, 0m);

    /// <summary>Money of any currency: two columns.</summary>
    public Money Price { get; private set; } = Money.Zero(Currency.HUF);

    /// <summary>Money always in euros: one column.</summary>
    public Money? TotalEur { get; private set; }

    public Country Country { get; private set; } = Country.HU;

    public static Till Of(Money gross, decimal litres, Country country, decimal? euros = null) =>
        new()
        {
            Supplier = Pricing.FromGross(gross, Standard, litres),
            Price = gross,
            TotalEur = euros is { } amount ? new Money(amount, Currency.EUR) : null,
            Country = country,
        };

    public void Total(Money euros) => TotalEur = euros;

    public static void Configure(EntityTypeBuilder<Till> builder)
    {
        builder.ToTable("Tills");
        builder.Money(l => l.TotalEur, Currency.EUR);
    }

    public new void Delete() => base.Delete();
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

        var columns = ColumnsOf(database.Context, "Tills");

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
        var till = database.Context.Model.FindEntityType(typeof(Till))!;

        var supplier = till.FindComplexProperty(nameof(Till.Supplier))!.ComplexType;
        var (currency, gross, country) = (supplier.FindProperty(nameof(Pricing.Currency))!, supplier.FindProperty(nameof(Pricing.Gross))!,
            till.FindProperty(nameof(Till.Country))!);

        Assert.Equal((3, true, false), (currency.GetMaxLength(), currency.IsFixedLength(), currency.IsUnicode()));
        Assert.Equal((2, true), (country.GetMaxLength(), country.IsFixedLength()));
        Assert.Equal((28, 9), (gross.GetPrecision(), gross.GetScale()));
        Assert.Equal((28, 9), (till.FindProperty(nameof(Till.TotalEur))!.GetPrecision(), till.FindProperty(nameof(Till.TotalEur))!.GetScale()));
    }

    [Fact]
    public async Task Money_a_price_and_a_country_are_saved_and_read_back_in_their_currency()
    {
        await using var database = await StartDatabaseAsync();
        var till = Till.Of(new Money(121.46m, Currency.EUR), 2m, Country.AT, euros: 99.5m);
        await till.Save(cancellationToken: TestContext.Current.CancellationToken);

        var stored = (await database.Load<Till>(till.Id, TestContext.Current.CancellationToken))!;

        Assert.Equal(till.Supplier, stored.Supplier);
        Assert.Equal((Currency.EUR, Currency.EUR), (stored.Supplier.Vat.Currency, stored.Supplier.GrossUnit.Currency));
        Assert.Equal(new Money(121.46m, Currency.EUR), stored.Price);
        Assert.Equal(new Money(99.5m, Currency.EUR), stored.TotalEur);
        Assert.Equal(Country.AT, stored.Country);
    }

    [Fact]
    public async Task Northern_Ireland_in_the_EU_VAT_area_is_saved_as_XI_and_read_back_as_itself()
    {
        await using var database = await StartDatabaseAsync();
        var till = Till.Of(new Money(10m, Currency.GBP), 1m, Country.XI);
        await till.Save(cancellationToken: TestContext.Current.CancellationToken);

        var stored = (await database.Load<Till>(till.Id, TestContext.Current.CancellationToken))!;
        var column = await database.Context.Database.SqlQueryRaw<string>("SELECT \"country\" AS \"Value\" FROM \"Tills\"")
            .SingleAsync(TestContext.Current.CancellationToken);

        Assert.Same(Country.XI, stored.Country);
        Assert.NotEqual(Country.GB, stored.Country);
        Assert.Equal("XI", column);
    }

    [Fact]
    public async Task A_query_reads_an_amount_of_a_price_as_its_column()
    {
        await using var database = await StartDatabaseAsync();
        await Till.Of(new Money(1270m, Currency.HUF), 10m, Country.HU).Save(cancellationToken: TestContext.Current.CancellationToken);
        await Till.Of(new Money(127m, Currency.EUR), 1m, Country.AT).Save(cancellationToken: TestContext.Current.CancellationToken);

        var forints = await database.Context.Set<Till>()
            .Where(l => l.Supplier.Currency == Currency.HUF && l.Supplier.Vat.Amount > 100m)
            .Select(l => l.Supplier.Vat.Amount)
            .ToListAsync(TestContext.Current.CancellationToken);
        var euros = await Till.Where(l => l.Supplier.Currency == Currency.EUR).Select(l => l.Supplier.Net);

        Assert.Equal([270m], forints);
        Assert.Equal([new Money(100m, Currency.EUR)], euros);
    }

    [Fact]
    public async Task Money_of_another_currency_in_a_one_currency_column_is_refused_before_it_is_written()
    {
        await using var database = await StartDatabaseAsync();
        var till = Till.Of(new Money(1m, Currency.HUF), 1m, Country.HU);
        till.Total(new Money(5m, Currency.HUF));

        var refused = await Record.ExceptionAsync(() => till.Save(cancellationToken: TestContext.Current.CancellationToken));

        Assert.IsType<CurrencyMismatch>(refused?.GetBaseException());
        Assert.Empty(await database.Context.Set<Till>().ToListAsync(TestContext.Current.CancellationToken));
    }

    private static List<string> ColumnsOf(DbContext context, string table) =>
        [.. context.GetService<IDesignTimeModel>().Model.GetRelationalModel().Tables
            .Single(t => t.Name == table).Columns
            .OrderBy(c => c.Name, StringComparer.Ordinal)
            .Select(c => $"{c.Name} {c.StoreType} {(c.IsNullable ? "NULL" : "NOT NULL")}")];

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
