using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rask.Data;
using Rask.Values;
using Rendered = Rask.Testing.Rendered;

namespace Rask.OldTests.Components;

/// <summary>What a sailor is paid: a share always in euros, and a tip in any currency.</summary>
public sealed partial class Purse : Aggregate<int>
{
    private Purse() { }

    /// <summary>The share, in one currency by its column.</summary>
    public Money? Share { get; private set; }

    /// <summary>The tip, in the currency it was given in.</summary>
    public Money? Tip { get; private set; }

    public static Task<Purse> Create(CreateRequest r) => Create<Purse>(r);

    public static void Configure(EntityTypeBuilder<Purse> builder) => builder.Money(p => p.Share, Currency.EUR);
}

/// <summary>A request's field over money of one currency shows that currency as text, as the aggregate's own model says it.</summary>
[Collection(CrewCollection.Name)]
public sealed class UiRequestFormMoneyTests : IDisposable
{
    private readonly InMemorySqlite _store = new();

    public void Dispose() => _store.Dispose();

    [Fact]
    public async Task Money_of_one_currency_offers_no_other_and_money_of_any_offers_them_all()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US"); // writes the euro as its sign, on any machine
        await using var database = await TestDatabase.Start(
            o => o.UseSqlite(_store.ConnectionString), cancellationToken: TestContext.Current.CancellationToken);
        _ = database.Context.Model;
        var request = new Purse.CreateRequest();

        var share = Rendered.Render(() => Ui.Form.Model(request)[r => [Ui.Input.Bind(() => r.Share).Label("Share")]]);
        var tip = Rendered.Render(() => Ui.Form.Model(request)[r => [Ui.Input.Bind(() => r.Tip).Label("Tip")]]);

        Assert.False(share.Exists("select"));
        Assert.Contains("€", share.TextOf("form"), StringComparison.Ordinal);
        Assert.True(tip.Exists("select"));
    }
}
