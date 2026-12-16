using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Rask.Data.Tests.Shapes;
using Rask.Data.Tests.Shapes.Coded;
using Rask.Data.Tests.Shapes.CodeTabled;
using Correction = Rask.Data.Tests.Shapes.Coded.Correction;

namespace Rask.Data.Tests;

/// <summary>
///     A code declared in code is a column of its stored value: an id named and indexed as a <c>References</c> names its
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
        var topUp = TopUp.In(FuelType.AdBlue, Correction.SelfCheck);

        await topUp.Save(cancellationToken: Token);

        var stored = (await TopUp.Find(topUp.Id, Token))!;
        Assert.Same(FuelType.AdBlue, stored.FuelType);
        Assert.Same(Correction.SelfCheck, stored.Correction);
    }

    [Fact]
    public void An_id_code_is_an_indexed_int_column_named_as_a_References_and_a_text_code_is_as_long_as_its_longest_value()
    {
        using var coded = CodedOn(o => o.UseSqlite(Sqlite));

        var topUp = coded.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(TopUp))!;

        var fuelType = topUp.FindProperty(nameof(TopUp.FuelType))!;
        Assert.Equal(("fuel_type_id", typeof(int)), (fuelType.GetColumnName(), fuelType.GetValueConverter()!.ProviderClrType));
        Assert.Contains(topUp.GetIndexes(), index => index.Properties.Single() == fuelType);
        Assert.Equal(1, topUp.FindProperty(nameof(TopUp.Correction))!.GetMaxLength());
        Assert.Empty(topUp.GetForeignKeys());
    }

    [Fact]
    public async Task Equality_inequality_and_Contains_over_a_code_are_answered_by_the_database()
    {
        await using var database = await StartDatabaseAsync();
        await TopUp.In(FuelType.Diesel).Save(cancellationToken: Token);
        await TopUp.In(FuelType.AdBlue, Correction.Amending).Save(cancellationToken: Token);
        FuelType[] wanted = [FuelType.AdBlue, FuelType.Leaded];

        var topUps = database.Context.Set<TopUp>();
        var counted = (
            await topUps.CountAsync(t => t.FuelType == FuelType.Diesel, Token),
            await topUps.CountAsync(t => t.FuelType != FuelType.Diesel, Token),
            await topUps.CountAsync(t => wanted.Contains(t.FuelType), Token),
            await topUps.CountAsync(t => t.Correction == Correction.Amending, Token));

        Assert.Equal((1, 1, 1, 1), counted);
    }

    [Fact]
    public async Task A_retired_value_is_refused_for_a_new_row_under_its_field()
    {
        await using var database = await StartDatabaseAsync();
        var topUp = TopUp.In(FuelType.Leaded);

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => topUp.Save(cancellationToken: Token));

        var failure = Assert.Single(refused.Failures);
        Assert.Equal(["FuelType"], failure.Fields);
        Assert.Contains("Ólmozott benzin", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_row_that_holds_a_retired_value_keeps_it_but_may_not_change_to_one()
    {
        await using var database = await StartDatabaseAsync();
        var topUp = TopUp.In(FuelType.Diesel);
        await topUp.Save(cancellationToken: Token);
        await database.Context.Set<TopUp>().Where(t => t.Id == topUp.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.FuelType, FuelType.Leaded), Token);

        var holding = (await TopUp.Find(topUp.Id, Token))!;
        holding.Tally(4);
        await holding.Save(cancellationToken: Token);
        var other = TopUp.In(FuelType.AdBlue);
        await other.Save(cancellationToken: Token);
        var changing = (await TopUp.Find(other.Id, Token))!;
        changing.Pay(FuelType.Leaded);

        await Assert.ThrowsAnyAsync<UnprocessableContent>(() => changing.Save(cancellationToken: Token));
        Assert.Equal(4, (await TopUp.Find(topUp.Id, Token))!.Pieces);
    }

    [Fact]
    public async Task A_stored_value_the_code_no_longer_declares_is_read_as_unknown_and_refused_when_written_anew()
    {
        await using var database = await StartDatabaseAsync();
        var topUp = TopUp.In(FuelType.Diesel);
        await topUp.Save(cancellationToken: Token);
        FuelType gone;
        using (GeneratedValueRules.Loading())
        {
            gone = FuelType.Create(42);
        }

        await database.Context.Set<TopUp>().Where(t => t.Id == topUp.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.FuelType, gone), Token);
        var stored = (await TopUp.Find(topUp.Id, Token))!;

        Assert.Equal((false, 42, "42"), (stored.FuelType.IsKnown, stored.FuelType.Value, stored.FuelType.Name));
        await Assert.ThrowsAnyAsync<UnprocessableContent>(() => TopUp.In(gone).Save(cancellationToken: Token));
    }

    [Fact]
    public void On_sqlite_moving_a_References_to_a_code_only_drops_the_foreign_key_and_the_table()
    {
        using var tabled = TabledOn(o => o.UseSqlite(Sqlite));
        using var coded = CodedOn(o => o.UseSqlite(Sqlite));

        var (forward, _) = ValueObjectMappingDiff.Between(tabled, coded);

        Assert.Equal(["DropForeignKeyOperation", "DropTableOperation"], forward.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void On_sql_server_offline_moving_a_References_to_a_code_only_drops_the_foreign_key_and_the_table()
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
