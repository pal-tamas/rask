using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>A tugboat a lighter must name, keyed by a typed id.</summary>
public readonly partial record struct TugboatId(int Value);

/// <summary>The aggregate a lighter's required reference names.</summary>
public sealed partial class Tugboat : Aggregate<TugboatId>
{
    private Tugboat() { }

    public string Name { get; private set; } = "";

    public static Task<Tugboat> Create(CreateRequest r) => Create<Tugboat>(r);

    public new void Delete() => base.Delete();
}

/// <summary>The aggregate a lighter's optional reference names, keyed by a plain number.</summary>
public sealed partial class Anchorage : Aggregate<int>
{
    private Anchorage() { }

    public string Berth { get; private set; } = "";

    public static Task<Anchorage> Create(CreateRequest r) => Create<Anchorage>(r);

    public new void Delete() => base.Delete();
}

/// <summary>An aggregate whose references are <c>BelongsTo</c>s: one required, one optional.</summary>
public sealed partial class Lighter : Aggregate<Guid>
{
    private Lighter() { }

    public string Name { get; private set; } = "";

    public BelongsTo<Tugboat> Tugboat { get; private set; }

    public BelongsTo<Anchorage>? Anchorage { get; private set; }

    public static Task<Lighter> Create(CreateRequest r) => Create<Lighter>(r);
    public void Update(UpdateRequest r) => base.Update(r);

    public new void Delete() => base.Delete();
}

/// <summary>
///     The generated writes take an aggregate's <c>BelongsTo</c> as the id of the row it names: a create writes it, an
///     update changes it, and an optional one left out is cleared — all through the generated key.
/// </summary>
public sealed class BelongsToFormTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_generated_create_writes_each_reference_as_the_id_it_holds()
    {
        await using var database = await StartDatabaseAsync();
        var (tugboat, anchorage) = await SaveTugboatAndAnchorageAsync("Hercules", "B-7");

        var created = await Lighter.Create(new() { Name = "Ore 1", Tugboat = tugboat, Anchorage = anchorage }, Token);
        var stored = (await database.Load<Lighter>(created.Id, Token))!;

        Assert.Equal((tugboat, (int?)anchorage), (stored.Tugboat.Id, stored.Anchorage?.Id));
    }

    [Fact]
    public async Task An_update_changes_one_reference_and_clears_the_optional_one_it_is_given_null_for()
    {
        await using var database = await StartDatabaseAsync();
        var (first, anchorage) = await SaveTugboatAndAnchorageAsync("Hercules", "B-7");
        var (second, _) = await SaveTugboatAndAnchorageAsync("Atlas", "C-1");
        var created = await Lighter.Create(new() { Name = "Ore 1", Tugboat = first, Anchorage = anchorage }, Token);

        await Lighter.Update(created.Id, new() { Name = "Ore 1", Tugboat = second, Anchorage = null }, Token);
        var stored = (await database.Load<Lighter>(created.Id, Token))!;

        Assert.Equal((second, (int?)null), (stored.Tugboat.Id, stored.Anchorage?.Id));
    }

    [Fact]
    public async Task A_refusal_over_the_generated_key_is_told_under_the_references_field()
    {
        await using var database = await StartDatabaseAsync();
        var lighter = database.Context.Model.FindEntityType(typeof(Lighter))!;

        var fields = (BelongsToRelationships.FieldOf(lighter.FindProperty("TugboatId")!),
            BelongsToRelationships.FieldOf(lighter.FindProperty("AnchorageId")!),
            BelongsToRelationships.FieldOf(lighter.FindProperty(nameof(Lighter.Name))!));

        Assert.Equal(("Tugboat", "Anchorage", "Name"), fields);
    }

    private static async Task<(TugboatId Tugboat, int Anchorage)> SaveTugboatAndAnchorageAsync(string name, string berth)
    {
        var tugboat = await Tugboat.Create(new() { Name = name }, Token);
        var anchorage = await Anchorage.Create(new() { Berth = berth }, Token);
        return (tugboat.Id, anchorage.Id);
    }

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
