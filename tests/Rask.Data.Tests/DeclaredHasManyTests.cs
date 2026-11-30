using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using DeclaredRack = Rask.Data.Tests.Shapes.Declared.Rack;
using DeclaredShelf = Rask.Data.Tests.Shapes.Declared.Shelf;
using OrderedDeclaredRackContext = Rask.Data.Tests.Shapes.Declared.OrderedDeclaredRackContext;
using StockedRack = Rask.Data.Tests.Shapes.Declared.StockedRack;

namespace Rask.Data.Tests;

/// <summary>
///     <c>public HasMany&lt;Shelf&gt; Shelves { get; } = [];</c> under <c>InOrder</c>: its children are inserted, load back,
///     and a child let go leaves the rack — on SQLite, through the same field as <c>= new()</c>. (The order an aggregate's
///     save keeps is OperationFormEntryTests', over Convoy's HasMany.)
/// </summary>
public sealed class DeclaredHasManyTests : IDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public DeclaredHasManyTests() => _connection.Open();

    public void Dispose() => _connection.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_HasMany_declared_with_a_collection_expression_inserts_its_children_loads_them_back_and_lets_one_go()
    {
        await using (var created = Context())
        {
            await created.Database.EnsureCreatedAsync(Token);
            var rack = new DeclaredRack { Id = Guid.CreateVersion7(), Name = "north" };
            rack.Stock(Made(3), Made(1), Made(2));
            created.Add(rack);
            await created.SaveChangesAsync(Token);
        }

        await using (var changed = Context())
        {
            var rack = await changed.Set<DeclaredRack>().Include(static r => r.Shelves).SingleAsync(Token);
            rack.Strip(rack.Shelves.Single(static s => s.Slots == 1));
            await changed.SaveChangesAsync(Token);
        }

        await using var read = Context();
        var stored = await read.Set<DeclaredRack>().Include(static r => r.Shelves).SingleAsync(Token);

        Assert.Equal([2, 3], stored.Shelves.Select(static s => s.Slots).Order());
    }

    [Fact]
    public void A_collection_expression_of_children_starts_the_HasMany_with_them_in_their_order()
    {
        var rack = new StockedRack();

        var slots = rack.Shelves.Select(static s => s.Slots);

        Assert.Equal([3, 1], slots);
    }

    private OrderedDeclaredRackContext Context() =>
        new(OptionsLayout.LikeAddDbContext<OrderedDeclaredRackContext>().UseSqlite(_connection).Options);

    private static DeclaredShelf Made(int slots) => new() { Id = Guid.CreateVersion7(), Slots = slots };
}
