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

/// <summary>An aggregate whose references are <c>References</c>s: one required, one optional.</summary>
public sealed partial class Lighter : Aggregate<Guid>
{
    private Lighter() { }

    public string Name { get; private set; } = "";

    public References<Tugboat> Tugboat { get; private set; }

    public References<Anchorage>? Anchorage { get; private set; }

    public static Task<Lighter> Create(CreateRequest r) => Create<Lighter>(r);
    public void Update(UpdateRequest r) => base.Update(r);

    public new void Delete() => base.Delete();
}

/// <summary>
///     The generated writes take an aggregate's <c>References</c> as the id of the row it names: a create writes it, an
///     update changes it, and an optional one left out is cleared — all through the generated key.
/// </summary>
public sealed class ReferencesFormTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_generated_create_writes_each_reference_as_the_id_it_holds()
    {
        await using var database = await StartDatabaseAsync();
        var (tugboat, anchorage) = await SaveTugboatAndAnchorageAsync("Hercules", "B-7");

        var created = await Lighter.Create("Ore 1", tugboat, anchorage: anchorage, cancellationToken: Token);
        var stored = (await database.Load<Lighter>(created.Id, Token))!;

        Assert.Equal((tugboat, (int?)anchorage), (stored.Tugboat.Id, stored.Anchorage?.Id));
    }

    [Fact]
    public async Task An_update_changes_one_reference_and_clears_the_optional_one_it_is_not_given()
    {
        await using var database = await StartDatabaseAsync();
        var (first, anchorage) = await SaveTugboatAndAnchorageAsync("Hercules", "B-7");
        var (second, _) = await SaveTugboatAndAnchorageAsync("Atlas", "C-1");
        var created = await Lighter.Create("Ore 1", first, anchorage: anchorage, cancellationToken: Token);

        await Lighter.Update(created.Id, "Ore 1", second, cancellationToken: Token);
        var stored = (await database.Load<Lighter>(created.Id, Token))!;

        Assert.Equal((second, (int?)null), (stored.Tugboat.Id, stored.Anchorage?.Id));
    }

    [Fact]
    public async Task A_refusal_over_the_generated_key_is_told_under_the_references_field()
    {
        await using var database = await StartDatabaseAsync();
        var lighter = database.Context.Model.FindEntityType(typeof(Lighter))!;

        var fields = (ReferencesRelationships.FieldOf(lighter.FindProperty("TugboatId")!),
            ReferencesRelationships.FieldOf(lighter.FindProperty("AnchorageId")!),
            ReferencesRelationships.FieldOf(lighter.FindProperty(nameof(Lighter.Name))!));

        Assert.Equal(("Tugboat", "Anchorage", "Name"), fields);
    }

    private static async Task<(TugboatId Tugboat, int Anchorage)> SaveTugboatAndAnchorageAsync(string name, string berth)
    {
        var tugboat = await Tugboat.Create(name, Token);
        var anchorage = await Anchorage.Create(berth, Token);
        return (tugboat.Id, anchorage.Id);
    }

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
