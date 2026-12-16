using Microsoft.EntityFrameworkCore;

// Beside Till, so Rask's Money is named here over the test project's own (GeneratedModelTests).
namespace Rask.Data.Tests.Monies;

using Money = Rask.Values.Money;

/// <summary>A receipt's prices: three monies, each its amount and currency.</summary>
public sealed record TotalsReceiptPrices
{
    private TotalsReceiptPrices() { } // EF materialization: a value object holding value objects binds no constructor

    public TotalsReceiptPrices(Money net, Money vat) => (Net, Vat, Gross) = (net, vat, net + vat);

    public Money Net { get; private set; } = Money.Zero(Currency.HUF);

    public Money Vat { get; private set; } = Money.Zero(Currency.HUF);

    public Money Gross { get; private set; } = Money.Zero(Currency.HUF);
}

/// <summary>A receipt: money in a value object, and money that may be none.</summary>
public sealed class TotalsReceipt : Aggregate<int>
{
    private TotalsReceipt() { }

    public string Shop { get; private set; } = "";

    public TotalsReceiptPrices Local { get; private set; } = new(Money.Zero(Currency.HUF), Money.Zero(Currency.HUF));

    public Money? Discount { get; private set; }

    public static TotalsReceipt Of(string shop, Money net, Money? discount = null) =>
        new() { Shop = shop, Local = new TotalsReceiptPrices(net, net * 0.27m), Discount = discount };
}

/// <summary>A model query's Sum, Average, Min and Max of money: in its currency, in SQL, two currencies refused.</summary>
public sealed class MoneyTotalTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task Money_in_a_value_object_is_totalled_in_its_currency_over_the_filtered_rows()
    {
        await using var database = await StartDatabaseAsync();
        await SeedReceiptsAsync();
        var forints = TotalsReceipt.Where(r => r.Local.Gross.Currency == Currency.HUF);

        var (sum, mean, least, greatest) = (await forints.Sum(r => r.Local.Gross, TestContext.Current.CancellationToken), await forints.Average(r => r.Local.Gross, TestContext.Current.CancellationToken),
            await forints.Min(r => r.Local.Gross, TestContext.Current.CancellationToken), await forints.Max(r => r.Local.Gross, TestContext.Current.CancellationToken));

        Assert.Equal(new Money(762m, Currency.HUF), sum);
        Assert.Equal(new Money(254m, Currency.HUF), mean);
        Assert.Equal(new Money(127m, Currency.HUF), least);
        Assert.Equal(new Money(381m, Currency.HUF), greatest);
    }

    [Fact]
    public async Task Money_of_two_currencies_is_refused_as_adding_them_is()
    {
        await using var database = await StartDatabaseAsync();
        await SeedReceiptsAsync();

        var refused = await Record.ExceptionAsync(() => TotalsReceipt.Where(r => r.Shop != "").Sum(r => r.Local.Gross, TestContext.Current.CancellationToken));

        Assert.IsType<CurrencyMismatch>(refused);
    }

    [Fact]
    public async Task No_rows_and_rows_holding_no_money_are_no_money()
    {
        await using var database = await StartDatabaseAsync();
        await SeedReceiptsAsync();

        var none = await TotalsReceipt.Where(r => r.Shop == "nowhere").Sum(r => r.Local.Gross, TestContext.Current.CancellationToken);
        var discounts = await TotalsReceipt.Where(r => r.Shop != "").Sum(r => r.Discount, TestContext.Current.CancellationToken);
        var undiscounted = await TotalsReceipt.Where(r => r.Shop == "b").Max(r => r.Discount, TestContext.Current.CancellationToken);

        Assert.Null(none);
        Assert.Equal(new Money(15m, Currency.HUF), discounts);
        Assert.Null(undiscounted);
    }

    [Fact]
    public async Task A_price_s_amount_is_in_the_price_s_currency_and_money_of_one_currency_in_that_one()
    {
        await using var database = await StartDatabaseAsync();
        await Till.Of(new Money(1270m, Currency.HUF), 10m, Country.HU, euros: 4m).Save(cancellationToken: TestContext.Current.CancellationToken);
        await Till.Of(new Money(127m, Currency.HUF), 1m, Country.HU, euros: 1.5m).Save(cancellationToken: TestContext.Current.CancellationToken);
        await Till.Of(new Money(127m, Currency.EUR), 1m, Country.AT).Save(cancellationToken: TestContext.Current.CancellationToken);

        var vat = await Till.Where(l => l.Supplier.Currency == Currency.HUF).Sum(l => l.Supplier.Vat, TestContext.Current.CancellationToken);
        var euros = await Till.Where(l => l.Country != Country.DE).Sum(l => l.TotalEur, TestContext.Current.CancellationToken);
        var mixed = await Record.ExceptionAsync(() => Till.Where(l => l.Country != Country.DE).Sum(l => l.Price, TestContext.Current.CancellationToken));

        Assert.Equal(new Money(297m, Currency.HUF), vat);
        Assert.Equal(new Money(5.5m, Currency.EUR), euros);
        Assert.IsType<CurrencyMismatch>(mixed);
    }

    [Fact]
    public async Task A_total_of_money_is_refused_on_a_locked_read()
    {
        await using var database = await StartDatabaseAsync();

        var refused = await Record.ExceptionAsync(() => TotalsReceipt.Where(r => r.Shop != "").ForUpdate().Sum(r => r.Local.Gross, TestContext.Current.CancellationToken));

        Assert.IsType<InvalidOperationException>(refused);
    }

    [Fact]
    public async Task A_total_of_money_reads_sql_aggregates_of_its_columns()
    {
        await using var database = await StartDatabaseAsync();
        var receipts = database.Context.Set<TotalsReceipt>().GroupBy(static _ => 1);

        var sql = receipts.Select(MoneyTotals<TotalsReceipt>.Totals(r => r.Local.Gross, MoneyTotal.Sum, fixedCurrency: null)).ToQueryString();

        Assert.Matches(@"(?i)sum\([^)]*local_gross_amount.*min\([^)]*local_gross_currency.*max\([^)]*local_gross_currency", sql.ReplaceLineEndings(" "));
    }

    // a, b, c in forints (gross 127, 254, 381), d in euros; discounts on a and c.
    private static async Task SeedReceiptsAsync()
    {
        foreach (var receipt in (TotalsReceipt[])
                 [
                     TotalsReceipt.Of("a", new Money(100m, Currency.HUF), new Money(10m, Currency.HUF)),
                     TotalsReceipt.Of("b", new Money(200m, Currency.HUF)),
                     TotalsReceipt.Of("c", new Money(300m, Currency.HUF), new Money(5m, Currency.HUF)),
                     TotalsReceipt.Of("d", new Money(10m, Currency.EUR)),
                 ])
        {
            await receipt.Save(cancellationToken: TestContext.Current.CancellationToken);
        }
    }

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
