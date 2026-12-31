using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>
///     Work that doesn't know its tenant gets no row of anybody's, by whichever door it asks: a read refuses, a write refuses, and nothing is changed. Inside
///     another tenant each door answers as if the row were not there.
/// </summary>
public sealed class NoTenantDoorsTests : IDisposable
{
    private static readonly Dictionary<string, Func<TestDatabase, Guid, Task<object?>>> Doors = new(StringComparer.Ordinal)
    {
        ["every row"] = static async (_, _) => await Ledger.All,
        ["a question"] = static async (_, id) => await Ledger.Where(l => l.Id == id),
        ["a projection"] = static async (_, _) => await Ledger.Select(l => l.Reference),
        ["Find"] = static async (_, id) => await Ledger.FindOrDefault(id),
        ["a count"] = static async (_, _) => await Ledger.Count() is > 0 and var n ? n : null,
        ["whether there is any"] = static async (_, id) => await Ledger.Any(l => l.Id == id) ? true : null,
        ["the rows below it"] = static async (_, _) => await LedgerEntry.All,
        ["the rows below it, counted"] = static async (_, _) => await LedgerEntry.Count() is > 0 and var n ? n : null,
        ["LINQ over the context"] = static async (db, _) => await db.Context.Set<Ledger>().AsNoTracking().Include(l => l.Entries).ToListAsync(Token),
        ["a join written by hand"] = static async (db, _) => await (from ledger in db.Context.Set<Ledger>() from entry in ledger.Entries select ledger.Reference + entry.Description).ToListAsync(Token),
        ["a bulk change"] = static async (db, _) => await db.Context.Set<Ledger>().ExecuteUpdateAsync(set => set.SetProperty(l => l.Reference, "taken"), Token) is > 0 and var n ? n : null,
        ["a bulk delete"] = static async (db, _) => await db.Context.Set<LedgerEntry>().ExecuteDeleteAsync(Token) is > 0 and var n ? n : null,
    };

    private readonly InMemorySqlite _sqlite = new();

    public static TheoryData<string> Every => [.. Doors.Keys];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _sqlite.Dispose();

    [Theory]
    [MemberData(nameof(Every))]
    public async Task With_no_tenant_the_door_is_shut(string door)
    {
        await using var database = await Started();
        var id = await Saved(database, Guid.NewGuid());

        await Assert.ThrowsAnyAsync<InvalidOperationException>(() => Doors[door](database, id));
        using (TenantInFlight.None())
        {
            await Assert.ThrowsAnyAsync<InvalidOperationException>(() => Doors[door](database, id));
        }

        await AssertUntouched();
    }

    [Theory]
    [MemberData(nameof(Every))]
    public async Task In_another_tenant_there_is_nothing_behind_it(string door)
    {
        await using var database = await Started();
        var id = await Saved(database, Guid.NewGuid());

        using (TenantInFlight.Use(Guid.NewGuid()))
        {
            Assert.True(await Doors[door](database, id) is null or System.Collections.ICollection { Count: 0 }, door);
        }

        await AssertUntouched();
    }

    // Without this, a door that opened to nobody at all would pass both.
    [Theory]
    [MemberData(nameof(Every))]
    public async Task In_its_own_tenant_the_row_is_there(string door)
    {
        await using var database = await Started();
        var tenant = Guid.NewGuid();
        var id = await Saved(database, tenant);

        using (TenantInFlight.Use(tenant))
        {
            Assert.True(await Doors[door](database, id) is not (null or System.Collections.ICollection { Count: 0 }), door);
        }
    }

    [Fact]
    public async Task A_new_row_with_no_tenant_is_refused()
    {
        await using var database = await Started();

        database.Context.Add(Ledger.For("nobody's"));

        await Assert.ThrowsAnyAsync<Exception>(() => database.Context.SaveChangesAsync(Token));
        using (TenantInFlight.Across())
        {
            Assert.Empty(await Ledger.All);
        }
    }

    private static async Task AssertUntouched()
    {
        using (TenantInFlight.Across())
        {
            Assert.Equal(["mine"], await Ledger.Select(l => l.Reference));
            Assert.Equal(["widgets"], await LedgerEntry.Select(e => e.Description));
        }
    }

    private static async Task<Guid> Saved(TestDatabase database, Guid tenant)
    {
        using (TenantInFlight.Use(tenant))
        {
            var ledger = Ledger.For("mine");
            ledger.Add("widgets");
            database.Context.Add(ledger);
            await database.Context.SaveChangesAsync(Token);
            database.Context.ChangeTracker.Clear();
            return ledger.Id;
        }
    }

    private Task<TestDatabase> Started() => TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
