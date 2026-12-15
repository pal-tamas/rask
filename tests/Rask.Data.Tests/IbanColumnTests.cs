using Microsoft.EntityFrameworkCore;
using Rask.Core.Forms;

namespace Rask.Data.Tests;

/// <summary>A vendor's bank account: Hungarian GIRO numbers read as well as IBANs.</summary>
public sealed partial record VendorAccount(string Value) : Iban(Value, Region: "HU");

/// <summary>A vendor, its bank account one column.</summary>
public sealed class Vendor : Aggregate<int>, IUpdatable
{
    private Vendor() { }

    public VendorAccount Account { get; private set; }

    public static Vendor Of(string account) => new() { Account = VendorAccount.Create(account, nameof(Account)) };
}

/// <summary>
///     An IBAN is one text column of 34 characters, holding its electronic form; a row stored before it was kept so — a
///     GIRO number, an IBAN with spaces, as older tables hold them — is loaded as it was stored and still read in each form.
/// </summary>
public sealed class IbanColumnTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task An_iban_round_trips_as_its_electronic_form_in_a_column_of_34()
    {
        await using var database = await TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), cancellationToken: TestContext.Current.CancellationToken);
        var vendor = Vendor.Of("11773016-11111018");
        await vendor.Save(cancellationToken: TestContext.Current.CancellationToken);

        var stored = await database.Load<Vendor>(vendor.Id, TestContext.Current.CancellationToken);

        var column = database.Context.Model.FindEntityType(typeof(Vendor))!.FindProperty(nameof(Vendor.Account))!;
        Assert.Equal(34, column.GetMaxLength());
        Assert.Equal("HU42117730161111101800000000", stored!.Account.Value);
        Assert.Equal("11773016-11111018", stored.Account.Domestic);
    }

    [Theory]
    [InlineData("11773016-11111018")]
    [InlineData("HU42 1177 3016 1111 1018 0000 0000")]
    [InlineData("hu42117730161111101800000000")]
    public async Task An_account_stored_before_it_was_kept_so_is_loaded_as_stored_and_read_as_its_iban(string legacyText)
    {
        await using var database = await TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), cancellationToken: TestContext.Current.CancellationToken);
        var vendor = Vendor.Of("11773016-11111018");
        await vendor.Save(cancellationToken: TestContext.Current.CancellationToken);
        var type = database.Context.Model.FindEntityType(typeof(Vendor))!;
        var sql = "UPDATE \"" + type.GetTableName() + "\" SET \"" + type.FindProperty(nameof(Vendor.Account))!.GetColumnName() + "\" = {0}";
        await database.Context.Database.ExecuteSqlRawAsync(sql, [legacyText], TestContext.Current.CancellationToken);

        var legacy = (await database.Load<Vendor>(vendor.Id, TestContext.Current.CancellationToken))!.Account;

        Assert.Equal(legacyText, legacy.Value);
        Assert.Equal(
            (Country.HU, "117730161111101800000000", "117", "11773016-11111018", "HU42 1177 3016 1111 1018 0000 0000"),
            (legacy.Country, legacy.Bban, legacy.Bank, legacy.Domestic, legacy.Grouped));
    }

    [Fact]
    public async Task An_account_stored_unreadable_is_loaded_as_stored_and_names_no_country()
    {
        await using var database = await TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), cancellationToken: TestContext.Current.CancellationToken);
        var vendor = Vendor.Of("11773016-11111018");
        await vendor.Save(cancellationToken: TestContext.Current.CancellationToken);
        var type = database.Context.Model.FindEntityType(typeof(Vendor))!;
        var sql = "UPDATE \"" + type.GetTableName() + "\" SET \"" + type.FindProperty(nameof(Vendor.Account))!.GetColumnName() + "\" = 'see the paper file'";
        await database.Context.Database.ExecuteSqlRawAsync(sql, TestContext.Current.CancellationToken);

        var legacy = (await database.Load<Vendor>(vendor.Id, TestContext.Current.CancellationToken))!.Account;

        Assert.Equal(("see the paper file", (Country?)null, "", "", "see the paper file", "see the paper file"),
            (legacy.Value, legacy.Country, legacy.Bban, legacy.Bank, legacy.Domestic, legacy.Grouped));
    }

    [Fact]
    public void A_form_over_an_account_is_told_by_its_check_what_an_iban_is()
    {
        Validate<string> check = VendorAccount.Check;

        var wrong = check("12345678");

        Assert.Equal(["Enter a valid IBAN, e.g. HU42 1177 3016 1111 1018 0000 0000."], wrong);
        Assert.Empty(check("11773016-11111018"));
        Assert.Empty(check("DE89 3704 0044 0532 0130 00"));
    }
}
