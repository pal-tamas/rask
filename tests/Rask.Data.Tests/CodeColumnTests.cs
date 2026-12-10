using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Rask.Data.Tests.Shapes;
using Rask.Data.Tests.Shapes.Coded;
using Rask.Data.Tests.Shapes.CodeTabled;
using Correction = Rask.Data.Tests.Shapes.Coded.Correction;
using Currency = Rask.Data.Tests.Shapes.Coded.Currency;

namespace Rask.Data.Tests;

/// <summary>
///     A code declared in code is a column of its stored value: an id named and indexed as a <c>BelongsTo</c> names its
///     own, compared in SQL, a retired value refused for a new write and a value no longer declared read as unknown.
/// </summary>
public sealed class CodeColumnTests : IDisposable
{
    private const string Sqlite = "Data Source=:memory:";

    private const string OfflineSqlServer = "Server=localhost;Database=rask;User Id=sa;Password=x;TrustServerCertificate=true";

    private readonly InMemorySqlite _sqlite = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task A_code_is_stored_as_its_value_and_read_back_as_the_declared_one()
    {
        await using var database = await StartDatabaseAsync();
        var transfer = Transfer.In(Currency.Eur, Correction.SelfCheck);

        await transfer.Save(cancellationToken: Token);

        var stored = (await Transfer.Find(transfer.Id, Token))!;
        Assert.Same(Currency.Eur, stored.Currency);
        Assert.Same(Correction.SelfCheck, stored.Correction);
    }

    [Fact]
    public void An_id_code_is_an_indexed_int_column_named_as_a_BelongsTo_and_a_text_code_is_as_long_as_its_longest_value()
    {
        using var coded = CodedOn(o => o.UseSqlite(Sqlite));

        var transfer = coded.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(Transfer))!;

        var currency = transfer.FindProperty(nameof(Transfer.Currency))!;
        Assert.Equal(("CurrencyId", typeof(int)), (currency.GetColumnName(), currency.GetValueConverter()!.ProviderClrType));
        Assert.Contains(transfer.GetIndexes(), index => index.Properties.Single() == currency);
        Assert.Equal(1, transfer.FindProperty(nameof(Transfer.Correction))!.GetMaxLength());
        Assert.Empty(transfer.GetForeignKeys());
    }

    [Fact]
    public async Task Equality_inequality_and_Contains_over_a_code_are_answered_by_the_database()
    {
        await using var database = await StartDatabaseAsync();
        await Transfer.In(Currency.Huf).Save(cancellationToken: Token);
        await Transfer.In(Currency.Eur, Correction.Amending).Save(cancellationToken: Token);
        Currency[] wanted = [Currency.Eur, Currency.Byr];

        var transfers = database.Context.Set<Transfer>();
        var counted = (
            await transfers.CountAsync(t => t.Currency == Currency.Huf, Token),
            await transfers.CountAsync(t => t.Currency != Currency.Huf, Token),
            await transfers.CountAsync(t => wanted.Contains(t.Currency), Token),
            await transfers.CountAsync(t => t.Correction == Correction.Amending, Token));

        Assert.Equal((1, 1, 1, 1), counted);
    }

    [Fact]
    public async Task A_retired_value_is_refused_for_a_new_row_under_its_field()
    {
        await using var database = await StartDatabaseAsync();
        var transfer = Transfer.In(Currency.Byr);

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => transfer.Save(cancellationToken: Token));

        var failure = Assert.Single(refused.Failures);
        Assert.Equal(["Currency"], failure.Fields);
        Assert.Contains("Fehérorosz rubel", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_row_that_holds_a_retired_value_keeps_it_but_may_not_change_to_one()
    {
        await using var database = await StartDatabaseAsync();
        var transfer = Transfer.In(Currency.Huf);
        await transfer.Save(cancellationToken: Token);
        await database.Context.Set<Transfer>().Where(t => t.Id == transfer.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.Currency, Currency.Byr), Token);

        var holding = (await Transfer.Find(transfer.Id, Token))!;
        holding.Tally(4);
        await holding.Save(cancellationToken: Token);
        var other = Transfer.In(Currency.Eur);
        await other.Save(cancellationToken: Token);
        var changing = (await Transfer.Find(other.Id, Token))!;
        changing.Pay(Currency.Byr);

        await Assert.ThrowsAnyAsync<UnprocessableContent>(() => changing.Save(cancellationToken: Token));
        Assert.Equal(4, (await Transfer.Find(transfer.Id, Token))!.Pieces);
    }

    [Fact]
    public async Task A_stored_value_the_code_no_longer_declares_is_read_as_unknown_and_refused_when_written_anew()
    {
        await using var database = await StartDatabaseAsync();
        var transfer = Transfer.In(Currency.Huf);
        await transfer.Save(cancellationToken: Token);
        Currency gone;
        using (GeneratedValueRules.Loading())
        {
            gone = Currency.Create(42);
        }

        await database.Context.Set<Transfer>().Where(t => t.Id == transfer.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.Currency, gone), Token);
        var stored = (await Transfer.Find(transfer.Id, Token))!;

        Assert.Equal((false, 42, "42"), (stored.Currency.IsKnown, stored.Currency.Value, stored.Currency.Name));
        await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Transfer.In(gone).Save(cancellationToken: Token));
    }

    [Fact]
    public void On_sqlite_moving_a_BelongsTo_to_a_code_only_drops_the_foreign_key_and_the_table()
    {
        using var tabled = TabledOn(o => o.UseSqlite(Sqlite));
        using var coded = CodedOn(o => o.UseSqlite(Sqlite));

        var (forward, _) = ValueObjectMappingDiff.Between(tabled, coded);

        Assert.Equal(["DropForeignKeyOperation", "DropTableOperation"], forward.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void On_sql_server_offline_moving_a_BelongsTo_to_a_code_only_drops_the_foreign_key_and_the_table()
    {
        using var tabled = TabledOn(o => o.UseSqlServer(OfflineSqlServer));
        using var coded = CodedOn(o => o.UseSqlServer(OfflineSqlServer));

        var (forward, _) = ValueObjectMappingDiff.Between(tabled, coded);

        Assert.Equal(["DropForeignKeyOperation", "DropTableOperation"], forward.Order(StringComparer.Ordinal));
    }

    private static CodedContext CodedOn(
        Func<DbContextOptionsBuilder<CodedContext>, DbContextOptionsBuilder<CodedContext>> provider) =>
        new(provider(OptionsLayout.LikeAddDbContext<CodedContext>()).Options);

    private static TabledContext TabledOn(
        Func<DbContextOptionsBuilder<TabledContext>, DbContextOptionsBuilder<TabledContext>> provider) =>
        new(provider(OptionsLayout.LikeAddDbContext<TabledContext>()).Options);

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
