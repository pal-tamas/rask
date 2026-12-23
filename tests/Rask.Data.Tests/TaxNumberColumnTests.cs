using Microsoft.EntityFrameworkCore;
using Rask.Core.Forms;

namespace Rask.Data.Tests;

/// <summary>A trading partner's tax number: Hungarian unless it carries another member state's prefix.</summary>
public sealed partial record PartnerVatNumber(string Value) : TaxNumber(Value, Region: "HU");

/// <summary>A partner, its tax number one column.</summary>
public sealed class TradingPartner : Aggregate<int>, IUpdatable
{
    private TradingPartner() { }

    public PartnerVatNumber TaxNumber { get; private set; }

    public static TradingPartner Of(string taxNumber) => new() { TaxNumber = PartnerVatNumber.Create(taxNumber, nameof(TaxNumber)) };
}

/// <summary>
///     A tax number is one text column of 16 characters, holding the country and the compacted national number; a row
///     stored before it was compacted is loaded as it was stored and still read in each form.
/// </summary>
public sealed class TaxNumberColumnTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task A_tax_number_round_trips_as_its_kept_form_in_a_column_of_16()
    {
        await using var database = await TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), cancellationToken: TestContext.Current.CancellationToken);
        var partner = TradingPartner.Of("12345676-2-41");
        await partner.Save(cancellationToken: TestContext.Current.CancellationToken);

        var stored = await database.Load<TradingPartner>(partner.Id, TestContext.Current.CancellationToken);

        var column = database.Context.Model.FindEntityType(typeof(TradingPartner))!.FindProperty(nameof(TradingPartner.TaxNumber))!;
        Assert.Equal(16, column.GetMaxLength());
        Assert.Equal("HU12345676241", stored!.TaxNumber.Value);
        Assert.Equal("12345676-2-41", stored.TaxNumber.Domestic);
    }

    [Fact]
    public async Task A_northern_irish_branch_number_round_trips_as_its_kept_form()
    {
        await using var database = await TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), cancellationToken: TestContext.Current.CancellationToken);
        var partner = TradingPartner.Of("xi 434 0314 94 001");
        await partner.Save(cancellationToken: TestContext.Current.CancellationToken);

        var stored = await database.Load<TradingPartner>(partner.Id, TestContext.Current.CancellationToken);

        Assert.Equal(("XI434031494001", Country.XI, "XI434031494001"), (stored!.TaxNumber.Value, stored.TaxNumber.Country, stored.TaxNumber.Community));
    }

    [Fact]
    public async Task A_number_stored_before_it_was_compacted_is_loaded_as_stored_and_read_in_its_region()
    {
        await using var database = await TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), cancellationToken: TestContext.Current.CancellationToken);
        var partner = TradingPartner.Of("12345676");
        await partner.Save(cancellationToken: TestContext.Current.CancellationToken);
        var type = database.Context.Model.FindEntityType(typeof(TradingPartner))!;
        var sql = "UPDATE \"" + type.GetTableName() + "\" SET \"" + type.FindProperty(nameof(TradingPartner.TaxNumber))!.GetColumnName() + "\" = '12345676'";
        await database.Context.Database.ExecuteSqlRawAsync(sql, TestContext.Current.CancellationToken);

        var legacy = (await database.Load<TradingPartner>(partner.Id, TestContext.Current.CancellationToken))!.TaxNumber;

        Assert.Equal("12345676", legacy.Value);
        Assert.Equal((Country.HU, "12345676", "12345676", "HU12345676"), (legacy.Country, legacy.National, legacy.Domestic, legacy.Community));
    }

    [Fact]
    public void A_form_over_a_tax_number_is_told_by_its_check_what_a_tax_number_is()
    {
        Validate<string> check = PartnerVatNumber.Check;

        var wrong = check("12345678");

        Assert.Equal(["Enter a valid tax number, e.g. 12345676-2-41."], wrong);
        Assert.Empty(check("HU 12345676"));
    }
}
