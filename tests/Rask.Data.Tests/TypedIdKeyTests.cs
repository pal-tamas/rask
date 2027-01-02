using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data.Tests;

// The one line each, as an app declares them (the Rask package completes them; this project does not run that
// generator, and the model needs nothing from it): the model registry converts each to its value.
public readonly partial record struct TerminalId(int Value);

public readonly partial record struct BarrelId(Guid Value);

// An id over an int keys an identity column: the store numbers the terminal, as it would an int key.
public sealed partial class Terminal : Aggregate<TerminalId>
{
    private Terminal() { }

    public string Name { get; private set; } = "";

    public static Task<Terminal> Create(CreateRequest r) => Create<Terminal>(r);
}

// An id over a Guid is the application's, made in the factory — and held by another aggregate, it is the same type.
public sealed class Barrel : Aggregate<BarrelId>
{
    private Barrel() { }

#pragma warning disable RASK269 // a typed id held by another aggregate is what these tests map
    public TerminalId Terminal { get; private set; }
#pragma warning restore RASK269

#pragma warning disable RASK269 // a typed id held by another aggregate is what these tests map
    public TerminalId? SpareTerminalId { get; private set; }
#pragma warning restore RASK269

    public static Barrel At(TerminalId terminal) => new() { Terminal = terminal };

    public void SpareAt(TerminalId terminal) => SpareTerminalId = terminal;
}

public sealed class TypedIdKeyTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));

    [Fact]
    public async Task An_int_typed_id_key_is_numbered_by_the_store_on_insert()
    {
        await using var database = await StartDatabaseAsync();
        var north = await GeneratedDrafts.Unsaved(() => Terminal.Create(new() { Name = "North" }));
        var south = await GeneratedDrafts.Unsaved(() => Terminal.Create(new() { Name = "South" }));

        database.Context.AddRange(north, south);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.True(north.Id.Value > 0);
        Assert.NotEqual(north.Id, south.Id);
        Assert.Equal("South", (await database.Load<Terminal>(south.Id, TestContext.Current.CancellationToken))!.Name);
    }

    [Fact]
    public async Task The_generated_create_leaves_an_int_typed_id_key_to_the_store()
    {
        await using var database = await StartDatabaseAsync();

        var terminal = await Terminal.Create(new() { Name = "East" }, TestContext.Current.CancellationToken);

        Assert.True(terminal.Id.Value > 0);
    }

    [Fact]
    public async Task The_key_convention_numbers_an_int_typed_id_and_leaves_a_Guid_one_to_the_application()
    {
        await using var database = await StartDatabaseAsync();

        ValueGenerated Of<TEntity>() =>
            database.Context.Model.FindEntityType(typeof(TEntity))!.FindPrimaryKey()!.Properties.Single().ValueGenerated;

        Assert.Equal(ValueGenerated.OnAdd, Of<Terminal>());
        Assert.Equal(ValueGenerated.Never, Of<Barrel>());
    }

    [Fact]
    public async Task A_Guid_typed_id_in_a_text_column_is_written_lower_case_and_read_back()
    {
        await using var database = await StartDatabaseAsync();
        var terminal = await GeneratedDrafts.Unsaved(() => Terminal.Create(new() { Name = "West" }));
        database.Context.Add(terminal);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var barrel = Barrel.At(terminal.Id);

        database.Context.Add(barrel);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(barrel.Id.Value.ToString(), await StoredIdOf<Barrel>(database));
        var loaded = (await database.Load<Barrel>(barrel.Id, TestContext.Current.CancellationToken))!;
        Assert.Equal(terminal.Id, loaded.Terminal);
        Assert.Equal(barrel.Id, await database.Context.Set<Barrel>().AsNoTracking().Where(c => c.Id == barrel.Id).Select(c => c.Id)
            .SingleAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_typed_id_another_aggregate_is_keyed_by_reads_back_typed_and_joins()
    {
        await using var database = await StartDatabaseAsync();
        var north = await GeneratedDrafts.Unsaved(() => Terminal.Create(new() { Name = "North" }));
        var south = await GeneratedDrafts.Unsaved(() => Terminal.Create(new() { Name = "South" }));
        database.Context.AddRange(north, south);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var spared = Barrel.At(north.Id);
        spared.SpareAt(south.Id);
        database.Context.AddRange(spared, Barrel.At(south.Id));
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var rows = await Barrel.Where(b => b.Terminal == north.Id);
        var spares = await Barrel.Where(b => b.SpareTerminal!.Name == "South")
            .Select(b => b.SpareTerminalId);
        var unspared = await Barrel.Where(b => b.SpareTerminalId == null).Count(TestContext.Current.CancellationToken);

        TerminalId terminal = Assert.Single(rows).Terminal;
        Assert.Equal(north.Id, terminal);
        Assert.Equal([south.Id], spares);
        Assert.Equal(1, unspared);
    }

    // A picker of a form that keeps the plain number or Guid: the row is asked for by the id the value is of.
    [Fact]
    public async Task A_picker_offers_rows_by_the_plain_value_of_a_typed_id()
    {
        var token = TestContext.Current.CancellationToken;
        await using var database = await StartDatabaseAsync();
        await Terminal.Create(new() { Name = "North" }, token);
        var south = await Terminal.Create(new() { Name = "South" }, token);
        var barrel = Barrel.At(south.Id);
        database.Context.Add(barrel);
        await database.Context.SaveChangesAsync(token);
        var source = Terminal.All.Choices(t => t.Id.Value, t => t.Name);

        var page = await source.Page("nor", 0, 10, picked: [south.Id.Value, 4711], cancellationToken: token);
        var found = await source.Find(south.Id.Value, token);
        var ofGuid = await Barrel.All.Choices(b => b.Id.Value, b => b.SpareTerminalId == null ? "none" : "one").Find(barrel.Id.Value, token);

        Assert.Equal(["North"], page.Rows.Select(row => row.Text));
        Assert.Equal([(south.Id.Value, "South")], page.Picked.Select(row => (row.Id, row.Text)));
        Assert.Equal("South", found?.Text);
        Assert.Equal((barrel.Id.Value, "none"), (ofGuid!.Value.Id, ofGuid.Value.Text));
    }

    // The column as the database holds it — not as EF Core reads it back, which would parse either case.
    private static async Task<string?> StoredIdOf<TEntity>(TestDatabase database)
    {
        var table = database.Context.Model.FindEntityType(typeof(TEntity))!.GetTableName();
        DbConnection connection = database.Context.Database.GetDbConnection();
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT \"Id\" FROM \"{table}\"";
        return (string?)await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
    }
}
