using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Rack = Rask.Data.Tests.Shapes.Declared.Rack;
using Shelf = Rask.Data.Tests.Shapes.Declared.Shelf;
using OrderedDeclaredRackContext = Rask.Data.Tests.Shapes.Declared.OrderedDeclaredRackContext;

namespace Rask.Data.Tests;

/// <summary>
///     <c>public partial HasMany&lt;Shelf&gt; Shelves { get; }</c>, completed by Rask: its children are inserted, load back in
///     the order kept by <c>InOrder</c>, and a child let go is deleted — on SQLite, through the same field as the older form.
/// </summary>
public sealed class DeclaredHasManyTests : IDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public DeclaredHasManyTests() => _connection.Open();

    public void Dispose() => _connection.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_partial_HasMany_round_trips_its_children_in_order_and_deletes_the_one_let_go()
    {
        await using (var created = Context())
        {
            await created.Database.EnsureCreatedAsync(Token);
            var rack = new Rack { Id = Guid.CreateVersion7(), Name = "north" };
            rack.Stock(Made(3), Made(1), Made(2));
            created.Add(rack);
            await created.SaveChangesAsync(Token);
        }

        await using (var changed = Context())
        {
            var rack = await changed.Set<Rack>().Include(static r => r.Shelves).SingleAsync(Token);
            rack.Strip(rack.Shelves[1]);
            await changed.SaveChangesAsync(Token);
        }

        await using var read = Context();
        var stored = await read.Set<Rack>().Include(static r => r.Shelves).SingleAsync(Token);

        Assert.Equal([3, 2], stored.Shelves.Select(static s => s.Slots));
        Assert.Equal(2, await read.Set<Shelf>().CountAsync(Token));
    }

    private OrderedDeclaredRackContext Context() =>
        new(OptionsLayout.LikeAddDbContext<OrderedDeclaredRackContext>().UseSqlite(_connection).Options);

    private static Shelf Made(int slots) => new() { Id = Guid.CreateVersion7(), Slots = slots };
}
