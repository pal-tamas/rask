using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;

namespace Rask.Providers.E2E.Tests;

/// <summary>A fare's prices in the currency it was paid in: a value object of three monies, each its amount and currency.</summary>
public sealed class FarePrices
{
    private FarePrices() { } // EF materialization: a value object holding value objects binds no constructor

    public FarePrices(Money net, Money vat) => (Net, Vat, Gross) = (net, vat, net + vat);

    public Money Net { get; private set; } = Money.Zero(Currency.HUF);

    public Money Vat { get; private set; } = Money.Zero(Currency.HUF);

    public Money Gross { get; private set; } = Money.Zero(Currency.HUF);
}

/// <summary>A fare, holding money every way Rask stores it.</summary>
public sealed class Fare
{
    public int Id { get; set; }

    public string Route { get; set; } = "";

    /// <summary>Three monies in a value object: six columns, <c>local_gross_amount</c>, <c>local_gross_currency</c>, ….</summary>
    public FarePrices Local { get; set; } = new(Money.Zero(Currency.HUF), Money.Zero(Currency.HUF));

    /// <summary>A price: five amounts and one currency, named as an older table names them (<c>supplier_gross_total</c>, decimal(18, 9)).</summary>
    public Pricing Supplier { get; set; } = Pricing.FromGross(Money.Zero(Currency.HUF), VatRate.Create(27m), 0m);

    /// <summary>Money that may be none: both its columns NULL.</summary>
    public Money? Tip { get; set; }

    /// <summary>Money always in euros: one column.</summary>
    public Money? TotalEur { get; set; }
}

/// <summary>The fares, their money mapped as an app's generated model maps it.</summary>
public sealed class FareDbContext(DbContextOptions<FareDbContext> options) : DbContext(options)
{
    public const string Schema = "rask_money_totals";

    // An amount of a price read in its price's currency, and a value object's one value as its column, as a RaskDbContext reads them.
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) => ValueObjectQueryOptionsExtension.Add(optionsBuilder);

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : Schema);
        modelBuilder.Entity<Fare>(b =>
        {
            b.Property(f => f.Id).ValueGeneratedNever();
            b.ComplexProperty(f => f.Local, local =>
            {
                local.ComplexProperty(p => p.Net);
                local.ComplexProperty(p => p.Vat);
                local.ComplexProperty(p => p.Gross);
            });

            // Eszaf's names and digits for a price's columns: the app's HasColumnName and HasPrecision have the last word.
            var supplier = PricingColumns.Map(b.ComplexProperty(f => f.Supplier), nameof(Fare.Supplier));
            foreach (var (amount, column) in (ReadOnlySpan<(string, string)>)
                     [
                         (nameof(Pricing.Gross), "supplier_gross_total"), (nameof(Pricing.Net), "supplier_net_total"),
                         (nameof(Pricing.Vat), "supplier_vat_price"), (nameof(Pricing.GrossUnit), "supplier_gross_unit_price"),
                         (nameof(Pricing.NetUnit), "supplier_net_unit_price"),
                     ])
            {
                supplier.Property<Money>(amount).HasColumnName(column).HasPrecision(18, 9);
            }

            b.ComplexProperty(f => f.Tip);
            b.Money(f => f.TotalEur, Currency.EUR);
        });
        modelBuilder.ApplyRaskConventions(this);
    }
}

/// <summary>
///     A total of money on every database, in one statement: <c>SUM</c>, <c>AVG</c>, <c>MIN</c> or <c>MAX</c> of the amount
///     column with the least and greatest of the currency column — of a money nested in a value object, of a price's amount
///     in the price's currency, and of money of one currency. A filter narrows it, a group-by totals each currency, no money
///     is null, a null money is left out, and two currencies are refused.
/// </summary>
public abstract class MoneyTotalParityTests(ProviderLeg leg) : ParityTests<FareDbContext>(leg)
{
    [Fact]
    public async Task Money_in_a_value_object_is_summed_averaged_and_bounded_in_its_currency_over_the_filtered_rows()
    {
        RequireServer();
        await SeedAsync();
        await using var db = Open();
        var forints = db.Set<Fare>().Where(f => f.Local.Gross.Currency == Currency.HUF);

        var sum = await Total(db, forints, f => f.Local.Gross, MoneyTotal.Sum);
        var mean = await Total(db, forints, f => f.Local.Gross, MoneyTotal.Average);
        var least = await Total(db, forints, f => f.Local.Gross, MoneyTotal.Min);
        var greatest = await Total(db, forints, f => f.Local.Gross, MoneyTotal.Max);

        Assert.Equal(new Money(762m, Currency.HUF), sum);
        Assert.Equal(new Money(254m, Currency.HUF), mean);
        Assert.Equal(new Money(127m, Currency.HUF), least);
        Assert.Equal(new Money(381m, Currency.HUF), greatest);
    }

    [Fact]
    public async Task Money_of_two_currencies_is_refused_and_totalled_per_currency_when_grouped_by_it()
    {
        RequireServer();
        await SeedAsync();
        await using var db = Open();

        var mixed = await Record.ExceptionAsync(() => Total(db, db.Set<Fare>(), f => f.Local.Gross, MoneyTotal.Sum));
        var grouped = await db.Set<Fare>()
            .GroupBy(f => f.Local.Gross.Currency)
            .Select(g => new Money(g.Sum(f => f.Local.Gross.Amount), g.Key))
            .ToListAsync(Ct);

        Assert.IsType<CurrencyMismatch>(mixed);
        Assert.Equal([new Money(12.7m, Currency.EUR), new Money(762m, Currency.HUF)], grouped.OrderBy(static m => m.Currency.Code, StringComparer.Ordinal));
    }

    [Fact]
    public async Task No_rows_are_no_money_for_every_total()
    {
        RequireServer();
        await SeedAsync();
        await using var db = Open();
        var none = db.Set<Fare>().Where(f => f.Route == "nowhere");

        var totals = new[]
        {
            await Total(db, none, f => f.Local.Gross, MoneyTotal.Sum), await Total(db, none, f => f.Local.Gross, MoneyTotal.Average),
            await Total(db, none, f => f.Local.Gross, MoneyTotal.Min), await Total(db, none, f => f.Local.Gross, MoneyTotal.Max),
        };

        Assert.All(totals, static total => Assert.Null(total));
    }

    [Fact]
    public async Task A_null_money_is_left_out_and_rows_holding_none_are_no_money()
    {
        RequireServer();
        await SeedAsync();
        await using var db = Open();

        var tips = await Total(db, db.Set<Fare>(), f => f.Tip, MoneyTotal.Sum);
        var meanTip = await Total(db, db.Set<Fare>(), f => f.Tip, MoneyTotal.Average);
        var untipped = await Total(db, db.Set<Fare>().Where(f => f.Route == "b" || f.Route == "d"), f => f.Tip, MoneyTotal.Sum);

        Assert.Equal(new Money(15m, Currency.HUF), tips);
        Assert.Equal(new Money(7.5m, Currency.HUF), meanTip);
        Assert.Null(untipped);
    }

    [Fact]
    public async Task A_price_s_amount_is_totalled_in_the_price_s_currency_and_money_of_one_currency_in_that_one()
    {
        RequireServer();
        await SeedAsync();
        await using var db = Open();

        var vat = await Total(db, db.Set<Fare>().Where(f => f.Supplier.Currency == Currency.HUF), f => f.Supplier.Vat, MoneyTotal.Sum);
        var mixed = await Record.ExceptionAsync(() => Total(db, db.Set<Fare>(), f => f.Supplier.Gross, MoneyTotal.Max));
        var euros = await Total(db, db.Set<Fare>(), f => f.TotalEur, MoneyTotal.Sum);
        var noEuros = await Total(db, db.Set<Fare>().Where(f => f.Route == "c"), f => f.TotalEur, MoneyTotal.Sum);

        Assert.Equal(new Money(162m, Currency.HUF), vat);
        Assert.IsType<CurrencyMismatch>(mixed);
        Assert.Equal(new Money(7.75m, Currency.EUR), euros);
        Assert.Null(noEuros);
    }

    [Fact]
    public async Task A_total_of_money_is_one_statement_of_sql_aggregates_over_the_columns()
    {
        RequireServer();
        await using var db = Open();
        var fares = db.Set<Fare>().Where(f => f.Route != "x").GroupBy(static _ => 1);

        var nested = Flat(fares.Select(MoneyTotals<Fare>.Totals(f => f.Local.Gross, MoneyTotal.Sum, fixedCurrency: null)).ToQueryString());
        var priced = Flat(fares.Select(MoneyTotals<Fare>.Totals(f => f.Supplier.Vat, MoneyTotal.Average, fixedCurrency: null)).ToQueryString());
        var euros = Flat(fares.Select(MoneyTotals<Fare>.Totals(f => f.TotalEur, MoneyTotal.Max, Currency.EUR)).ToQueryString());

        Assert.Matches(@"(?i)sum\([^)]*local_gross_amount.*min\([^)]*local_gross_currency.*max\([^)]*local_gross_currency.*WHERE", nested);
        Assert.Matches(@"(?i)avg\([^)]*supplier_vat_price.*min\([^)]*supplier_currency.*max\([^)]*supplier_currency", priced);
        Assert.Matches(@"(?i)max\([^)]*total_eur", euros);
        Assert.DoesNotMatch(@"(?i)currency", euros);
    }

    private protected override FareDbContext Open() => Leg.Open<FareDbContext>(static o => new FareDbContext(o));

    private static Task<Money?> Total(
        FareDbContext db, IQueryable<Fare> rows, System.Linq.Expressions.Expression<Func<Fare, Money?>> value, MoneyTotal total) =>
        MoneyTotals<Fare>.Of(db.Model, rows, value, total, Ct);

    // The SQL on one line, its parameter declarations left out.
    private static string Flat(string sql) =>
        Regex.Replace(Regex.Replace(sql, @"^(\.param|DECLARE|SET|-- ).*$", "", RegexOptions.Multiline), @"\s+", " ").Trim();

    // a, b, c in forints (gross 127, 254, 381; VAT 27, 54, 81), d in euros (12.70). Tips on a and c; euros on all but c.
    private async Task SeedAsync()
    {
        await using var db = Open();
        db.AddRange(
            Fared(1, "a", new Money(100m, Currency.HUF), 10m, 1.5m),
            Fared(2, "b", new Money(200m, Currency.HUF), null, 2.25m),
            Fared(3, "c", new Money(300m, Currency.HUF), 5m, null),
            Fared(4, "d", new Money(10m, Currency.EUR), null, 4m));
        await db.SaveChangesAsync(Ct);
    }

    private static Fare Fared(int id, string route, Money net, decimal? tip, decimal? euros)
    {
        var vat = net * 0.27m;
        return new Fare
        {
            Id = id,
            Route = route,
            Local = new FarePrices(net, vat),
            Supplier = Pricing.FromGross(net + vat, VatRate.Create(27m), 1m),
            Tip = tip is { } forints ? new Money(forints, Currency.HUF) : null,
            TotalEur = euros is { } amount ? new Money(amount, Currency.EUR) : null,
        };
    }
}

public sealed class SqliteMoneyTotalParityTests() : MoneyTotalParityTests(ProviderLeg.Sqlite("money-totals"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerMoneyTotalParityTests() : MoneyTotalParityTests(ProviderLeg.SqlServer("rask_e2e_money_totals"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresMoneyTotalParityTests() : MoneyTotalParityTests(ProviderLeg.Postgres(FareDbContext.Schema));
