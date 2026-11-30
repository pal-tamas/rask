using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>A tugboat a lighter must name, keyed by a typed id.</summary>
public readonly partial record struct TugboatId(int Value);

/// <summary>The aggregate a lighter's required reference names.</summary>
public sealed class Tugboat : Aggregate<TugboatId>, IHasForm, IDeletable
{
    private Tugboat() { }

    public string Name { get; private set; } = "";
}

/// <summary>The aggregate a lighter's optional reference names, keyed by a plain number.</summary>
public sealed class Anchorage : Aggregate<int>, IHasForm, IDeletable
{
    private Anchorage() { }

    public string Berth { get; private set; } = "";
}

/// <summary>An aggregate with a form whose references are <c>BelongsTo</c>s: one required, one optional.</summary>
public sealed class Lighter : Aggregate<Guid>, IHasForm, IDeletable
{
    private Lighter() { }

    public string Name { get; private set; } = "";

    public BelongsTo<Tugboat> Tugboat { get; private set; }

    public BelongsTo<Anchorage>? Anchorage { get; private set; }
}

/// <summary>
///     A form over an aggregate's <c>BelongsTo</c> holds the id of the row it names: a create writes it, an edit form
///     carries it and changes it, and an optional one left empty is cleared — all through the generated key.
/// </summary>
public sealed class BelongsToFormTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task A_create_from_the_model_writes_each_reference_as_the_id_it_holds()
    {
        await using var database = await StartDatabaseAsync();
        var (tugboat, anchorage) = await SaveTugboatAndAnchorageAsync("Hercules", "B-7");
        var model = new LighterModel { Name = "Ore 1", Tugboat = tugboat, Anchorage = anchorage };

        var created = await Lighter.Create(model, cancellationToken: TestContext.Current.CancellationToken);
        var stored = (await database.Load<Lighter>(created.Id, TestContext.Current.CancellationToken))!;

        Assert.Equal((tugboat, (int?)anchorage), (stored.Tugboat.Id, stored.Anchorage?.Id));
    }

    [Fact]
    public async Task The_edit_form_carries_the_ids_an_update_changes_one_and_clears_the_optional_one()
    {
        await using var database = await StartDatabaseAsync();
        var (first, anchorage) = await SaveTugboatAndAnchorageAsync("Hercules", "B-7");
        var (second, _) = await SaveTugboatAndAnchorageAsync("Atlas", "C-1");
        var created = await Lighter.Create(
            new LighterModel { Name = "Ore 1", Tugboat = first, Anchorage = anchorage }, cancellationToken: TestContext.Current.CancellationToken);

        var model = (await Lighter.Model(created.Id, cancellationToken: TestContext.Current.CancellationToken))!;
        var carried = (model.Tugboat, model.Anchorage);
        model.Tugboat = second;
        model.Anchorage = null;
        await Lighter.Update(created.Id, model, cancellationToken: TestContext.Current.CancellationToken);
        var stored = (await database.Load<Lighter>(created.Id, TestContext.Current.CancellationToken))!;

        Assert.Equal(((TugboatId?)first, (int?)anchorage), carried);
        Assert.Equal((second, (int?)null), (stored.Tugboat.Id, stored.Anchorage?.Id));
    }

    [Fact]
    public async Task A_new_model_picks_nothing_and_a_required_reference_left_empty_is_refused_under_its_field()
    {
        await using var database = await StartDatabaseAsync();
        var model = new LighterModel { Name = "Ore 1" };

        var refused = await Assert.ThrowsAsync<RaskValidationException>(
            () => Lighter.Create(model, cancellationToken: TestContext.Current.CancellationToken));

        Assert.Null(new LighterModel().Tugboat);
        Assert.Equal(["Tugboat"], refused.Failures.SelectMany(static f => f.Fields));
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
        var tugboat = await Tugboat.Create(new TugboatModel { Name = name }, cancellationToken: TestContext.Current.CancellationToken);
        var anchorage = await Anchorage.Create(new AnchorageModel { Berth = berth }, cancellationToken: TestContext.Current.CancellationToken);
        return (tugboat.Id, anchorage.Id);
    }

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
