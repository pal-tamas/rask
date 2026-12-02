using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>
///     A reference that names no row is refused under its member in the referenced aggregate's name — by the save's own
///     foreign key, with nothing asked before it — and an id an operation entry is handed is asked, once per aggregate,
///     before the step runs.
/// </summary>
public sealed class MissingReferenceTests : IDisposable
{
    private static readonly Guid Acme = new("7b2e1d4f-3c8a-4f0b-9d2c-0000000000a1");
    private static readonly Guid Globex = new("7b2e1d4f-3c8a-4f0b-9d2c-0000000000b2");

    private readonly InMemorySqlite _sqlite = new();
    private readonly SqlCommandLog _commands = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task A_reference_to_no_row_is_refused_under_its_member_with_nothing_asked_before_the_save()
    {
        await using var database = await Start();
        _commands.Clear();

        var refused = await Assert.ThrowsAsync<RaskValidationException>(() => Vase.Thrown(KilnId.Create()).Save(cancellationToken: Token));

        Assert.Equal(["No such kiln."], refused.Errors["FiredIn"]);
        Assert.DoesNotContain(_commands.Texts.TakeWhile(static t => !t.Contains("INSERT", StringComparison.Ordinal)), static t => t.Contains("kilns", StringComparison.Ordinal));
        Assert.Equal(0, await database.Context.Set<Vase>().CountAsync(Token));
    }

    [Fact]
    public async Task A_reference_to_a_row_that_is_there_saves()
    {
        await using var database = await Start();
        var kiln = await Built("north");

        await Vase.Thrown(kiln).Save(cancellationToken: Token);

        Assert.Equal(1, await database.Context.Set<Vase>().CountAsync(Token));
    }

    [Fact]
    public async Task The_references_own_sentence_overrides_the_default()
    {
        await using var database = await Start();

        var refused = await Assert.ThrowsAsync<RaskValidationException>(
            () => Vase.Thrown(backup: KilnId.Create()).Save(cancellationToken: Token));

        Assert.Equal(["That kiln is gone."], refused.Errors["Backup"]);
    }

    [Fact]
    public async Task Every_reference_that_names_no_row_is_told_at_once()
    {
        await using var database = await Start();
        var kiln = await Built("north");

        var refused = await Assert.ThrowsAsync<RaskValidationException>(
            () => Vase.Thrown(KilnId.Create(), KilnId.Create()).Save(cancellationToken: Token));
        var one = await Assert.ThrowsAsync<RaskValidationException>(
            () => Vase.Thrown(kiln, KilnId.Create()).Save(cancellationToken: Token));

        Assert.Equal(["Backup", "FiredIn"], refused.Errors.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(["Backup"], one.Errors.Keys);
    }

    [Fact]
    public async Task An_id_list_an_entry_is_handed_is_refused_under_the_place_of_the_one_missing()
    {
        await using var database = await Start();
        var (north, south) = (await Built("north"), await Built("south"));
        var vase = await Thrown();

        var refused = await Assert.ThrowsAsync<RaskValidationException>(
            () => Vase.Fire(vase, [north, KilnId.Create(), south], Token));

        Assert.Equal(["Kilns[1]"], refused.Errors.Keys);
        Assert.Equal(["No such kiln."], refused.Errors["Kilns[1]"]);
        Assert.Equal(0, (await database.Load<Vase>(vase, Token))!.Firings);
    }

    [Fact]
    public async Task An_id_in_a_row_of_a_list_is_refused_under_its_row()
    {
        await using var database = await Start();
        var north = await Built("north");
        var vase = await Thrown();

        var refused = await Assert.ThrowsAsync<RaskValidationException>(
            () => Vase.Log(vase, [new FiringRow(north, 3), new FiringRow(KilnId.Create(), 5)], Token));

        Assert.Equal(["Rows[1].Kiln"], refused.Errors.Keys);
    }

    [Fact]
    public async Task Another_tenants_id_is_missing_and_a_null_one_is_not_asked()
    {
        await using var database = await Start();
        var globex = await Opened(Globex, "globex");
        var acme = await Opened(Acme, "acme");
        var vase = await Thrown();

        using (Tenant.Use(Acme))
        {
            var refused = await Assert.ThrowsAsync<RaskValidationException>(() => Vase.Show(vase, globex, null, Token));
            await Vase.Show(vase, acme, null, Token);

            Assert.Equal(["No such studio."], refused.Errors["Studio"]);
            Assert.Equal(1, (await database.Load<Vase>(vase, Token))!.Shown);
        }
    }

    [Fact]
    public async Task A_step_that_moves_a_belongs_to_onto_another_tenants_row_is_refused_under_its_member()
    {
        await using var database = await Start();
        var globex = await Opened(Globex, "globex");
        var glaze = await Mixed(Acme);

        using (Tenant.Use(Acme))
        {
            var found = (await Glaze.Find(glaze, cancellationToken: Token))!;
            found.MoveTo(globex);

            var refused = await Assert.ThrowsAsync<RaskValidationException>(() => found.Save(cancellationToken: Token));

            Assert.Equal(["MixedAt"], refused.Errors.Keys);
            Assert.Null((await database.Load<Glaze>(glaze, Token))!.MixedAt);
        }
    }

    [Fact]
    public async Task An_entry_handed_another_tenants_id_for_a_belongs_to_is_refused_before_its_step()
    {
        await using var database = await Start();
        var globex = await Opened(Globex, "globex");
        var glaze = await Mixed(Acme);

        using (Tenant.Use(Acme))
        {
            var refused = await Assert.ThrowsAsync<RaskValidationException>(() => Glaze.MoveTo(glaze, globex, Token));

            Assert.Equal(["No such studio."], refused.Errors["Studio"]);
            Assert.Null((await database.Load<Glaze>(glaze, Token))!.MixedAt);
        }
    }

    [Fact]
    public async Task The_ids_of_one_aggregate_are_asked_in_one_query_the_save_does_not_repeat()
    {
        await using var database = await Start();
        var studio = await Opened(Acme, "acme");
        var glaze = await Mixed(Acme);

        using (Tenant.Use(Acme))
        {
            _commands.Clear();
            await Glaze.MoveTo(glaze, studio, Token);

            Assert.Single(_commands.Texts, static t => t.Contains("FROM \"studios\"", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task A_dry_run_is_told_the_missing_id_and_a_factory_its_own()
    {
        await using var database = await Start();
        var vase = await Thrown();

        var tried = await Vase.DryRunFire(vase, [KilnId.Create()], Token);
        var built = await Assert.ThrowsAsync<RaskValidationException>(() => Vase.Throw(KilnId.Create(), Token));
        var nothing = await Vase.Throw(null, Token);

        Assert.Equal(["Kilns[0]"], Assert.Single(tried).Fields);
        Assert.Equal(["No such kiln."], built.Errors["Kiln"]);
        Assert.Null(nothing.FiredIn);
    }

    [Fact]
    public async Task A_reference_is_named_by_its_own_Display_never_by_the_aggregate()
    {
        await using var database = await Start();

        var refused = await Assert.ThrowsAsync<RaskValidationException>(() => Vase.Thrown(kept: KilnId.Create()).Save(cancellationToken: Token));

        Assert.Equal(["No such égető."], refused.Errors["Kept"]);
    }

    [Fact]
    public async Task An_id_an_entry_is_handed_is_named_by_its_parameters_Display_else_by_the_property_it_writes()
    {
        await using var database = await Start();
        var vase = await Thrown();

        var rested = await Assert.ThrowsAsync<RaskValidationException>(() => Vase.Rest(vase, KilnId.Create(), Token));
        var kept = await Assert.ThrowsAsync<RaskValidationException>(() => Vase.Keep(vase, KilnId.Create(), Token));

        Assert.Equal(["No such kemence."], rested.Errors["Oven"]);
        Assert.Equal(["No such égető."], kept.Errors["Kept"]);
    }

    [Theory]
    [InlineData(typeof(Kiln), null, "kiln")]
    [InlineData(typeof(NamedKiln), null, "named kiln")]
    [InlineData(typeof(Kiln), nameof(LabelledHolder.Oven), "cég")]
    [InlineData(typeof(FuelingStationCategory), null, "fueling station category")]
    [InlineData(typeof(VINRecord), null, "VIN record")]
    public void A_missing_rows_name_is_the_members_label_then_the_type_name_never_a_DisplayName(Type aggregate, string? member, string expected)
    {
        var labelled = member is null ? null : typeof(LabelledHolder).GetProperty(member);

        var name = MissingSentence.NameOf(aggregate, labelled);

        Assert.Equal(expected, name);
    }

    private static async Task<KilnId> Built(string name)
    {
        var kiln = Kiln.Built(name);
        await kiln.Save(cancellationToken: Token);
        return kiln.Id;
    }

    private static async Task<VaseId> Thrown()
    {
        var vase = Vase.Thrown();
        await vase.Save(cancellationToken: Token);
        return vase.Id;
    }

    private static async Task<StudioId> Opened(Guid tenant, string name)
    {
        using (Tenant.Use(tenant))
        {
            var studio = Studio.Opened(name);
            await studio.Save(cancellationToken: Token);
            return studio.Id;
        }
    }

    private static async Task<GlazeId> Mixed(Guid tenant)
    {
        using (Tenant.Use(tenant))
        {
            var glaze = Glaze.Mixed();
            await glaze.Save(cancellationToken: Token);
            return glaze.Id;
        }
    }

    private Task<TestDatabase> Start() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString).AddInterceptors(_commands));

    // The aggregate's own [DisplayName] names nothing: one aggregate is referenced under many names.
    [System.ComponentModel.DisplayName("Kemence")]
    private sealed class NamedKiln;

    private sealed class FuelingStationCategory;

    private sealed class VINRecord;

    private sealed class LabelledHolder
    {
        [System.ComponentModel.DataAnnotations.Display(Name = "Cég")]
        public int Oven { get; init; }
    }
}
