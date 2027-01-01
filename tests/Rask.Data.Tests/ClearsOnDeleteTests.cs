using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Rask.Data.Tests.Shapes;
using Rask.Data.Tests.Shapes.Referenced;

namespace Rask.Data.Tests;

/// <summary>
///     A reference to another aggregate refuses that aggregate's delete — a nullable one too — naming who uses it, unless
///     it says <c>ClearsOnDelete()</c>: then the delete clears it in the same save, and each referencing aggregate raises
///     its <c>XUpdated</c>, its rules asked and its version moved, as an update of its own would.
/// </summary>
public sealed class ClearsOnDeleteTests : IDisposable
{
    private static readonly Guid Acme = new("0f5c2d1e-7a44-4b8e-9c61-2e3d4f5a6b7c");
    private static readonly Guid Globex = new("a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d");

    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_nullable_reference_refuses_the_delete_saying_who_uses_it()
    {
        await using var database = await Start();
        var berth = await Seed(database, CdBerth.Named("north"));
        await Seed(database, CdCrane.At(berth));

        var refused = await Assert.ThrowsAsync<InUse>(
            () => GeneratedModelWrites.Delete<CdBerth>(berth.Id, version: null, static x => x.Delete(), cancellationToken: Token));

        Assert.Equal(SentenceOf<CdCrane>(database), Assert.Single(refused.Failures).Message);
        Assert.Contains("crane", Assert.Single(refused.Failures).Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, await Count<CdBerth>(database));
    }

    [Fact]
    public async Task A_nullable_reference_the_context_tracks_is_refused_too_never_cleared_behind_its_back()
    {
        await using var database = await Start();
        var berth = await Seed(database, CdBerth.Named("north"));
        await Seed(database, CdCrane.At(berth));
        var crane = await database.Context.Set<CdCrane>().SingleAsync(Token);

        var refused = await Assert.ThrowsAsync<InUse>(
            () => GeneratedModelWrites.Delete<CdBerth>(berth.Id, version: null, static x => x.Delete(), database.Context, Token));

        Assert.Equal(SentenceOf<CdCrane>(database), Assert.Single(refused.Failures).Message);
        Assert.Equal(berth.Id, database.Context.Entry(crane).Property("StandsAtId").CurrentValue);
        Assert.NotEqual(EntityState.Modified, database.Context.Entry(crane).State);
    }

    [Fact]
    public async Task A_required_reference_still_refuses_the_delete_saying_who_uses_it()
    {
        await using var database = await Start();
        var berth = await Seed(database, CdBerth.Named("north"));
        await Seed(database, CdDock.Of(berth));

        var refused = await Assert.ThrowsAsync<InUse>(
            () => GeneratedModelWrites.Delete<CdBerth>(berth.Id, version: null, static x => x.Delete(), cancellationToken: Token));

        Assert.Equal(SentenceOf<CdDock>(database), Assert.Single(refused.Failures).Message);
        Assert.Equal(1, await Count<CdBerth>(database));
    }

    [Fact]
    public async Task A_tracked_nullable_reference_to_a_part_the_delete_takes_along_is_refused_never_cleared()
    {
        await using var database = await Start();
        var berth = await Seed(database, CdBerth.Named("north"));
        var tug = await Seed(database, CdTug.TiedTo("tow", berth, lines: 1));
        await Seed(database, CdBollard.Holding(tug.Lines.Single()));
        var bollard = await database.Context.Set<CdBollard>().SingleAsync(Token);

        var refused = await Assert.ThrowsAsync<InUse>(
            () => GeneratedModelWrites.Delete<CdTug>(tug.Id, version: null, static x => x.Delete(), database.Context, Token));

        Assert.Equal(SentenceOf<CdBollard>(database), Assert.Single(refused.Failures).Message);
        Assert.Equal(tug.Lines.Single().Id, database.Context.Entry(bollard).Property("HoldsId").CurrentValue);
        Assert.NotEqual(EntityState.Modified, database.Context.Entry(bollard).State);
    }

    [Fact]
    public async Task A_tracked_required_reference_to_a_part_the_delete_takes_along_is_the_InUse_refusal_not_EF_Cores_exception()
    {
        await using var database = await Start();
        var berth = await Seed(database, CdBerth.Named("north"));
        var tug = await Seed(database, CdTug.TiedTo("tow", berth, lines: 1));
        await Seed(database, CdCleat.On(tug.Lines.Single()));
        await database.Context.Set<CdCleat>().SingleAsync(Token);

        var refused = await Assert.ThrowsAsync<InUse>(
            () => GeneratedModelWrites.Delete<CdTug>(tug.Id, version: null, static x => x.Delete(), database.Context, Token));

        Assert.Equal(SentenceOf<CdCleat>(database), Assert.Single(refused.Failures).Message);
    }

    [Fact]
    public async Task An_untracked_reference_to_a_part_the_delete_takes_along_is_refused_by_the_database_with_the_sentence()
    {
        await using var database = await Start();
        var berth = await Seed(database, CdBerth.Named("north"));
        var tug = await Seed(database, CdTug.TiedTo("tow", berth, lines: 1));
        await Seed(database, CdBollard.Holding(tug.Lines.Single()));

        var refused = await Assert.ThrowsAsync<InUse>(
            () => GeneratedModelWrites.Delete<CdTug>(tug.Id, version: null, static x => x.Delete(), cancellationToken: Token));

        Assert.Equal(SentenceOf<CdBollard>(database), Assert.Single(refused.Failures).Message);
        Assert.Equal(1, await Count<CdTug>(database));
    }

    [Fact]
    public async Task ClearsOnDelete_nulls_every_referencing_row_and_each_aggregate_raises_its_update()
    {
        await using var database = await Start();
        var berth = await Seed(database, CdBerth.Named("north"));
        var first = await Seed(database, CdBarge.At("ada", berth));
        var second = await Seed(database, CdBarge.At("bea", berth));
        var tug = await Seed(database, CdTug.TiedTo("tow", berth, lines: 2));
        CdBarge.UpdatingAsked = 0;
        using var events = Events.Fake();

        await GeneratedModelWrites.Delete<CdBerth>(berth.Id, version: null, static x => x.Delete(), cancellationToken: Token);

        database.Context.ChangeTracker.Clear();
        var barges = await database.Context.Set<CdBarge>().ToListAsync(Token);
        var lines = await database.Context.Set<CdTugLine>().ToListAsync(Token);
        Assert.Equal(0, await Count<CdBerth>(database));
        Assert.All(barges, b => Assert.Null(b.MooredAt));
        Assert.All(barges, b => Assert.Equal(new RowVersion(first.Version.Value + 1), b.Version));
        Assert.Equal(2, lines.Count);
        Assert.All(lines, l => Assert.Null(l.TiedTo));
        Assert.Equal(2, CdBarge.UpdatingAsked);
        var updated = events.Raised<CdBargeUpdated>().All;
        Assert.Equal(new[] { first.Id, second.Id }.Order(), updated.Select(e => e.Id).Order());
        Assert.All(updated, e => Assert.Equal(["MooredAt"], e.Changed.Members));
        Assert.Equal(tug.Id, events.Raised<CdTugUpdated>().Only().Id);
        Assert.Equal(berth.Id, events.Raised<CdBerthDeleted>().Only().Id);
    }

    // What a delete's button asks before it is pressed: nothing refuses it, and trying it clears nothing.
    [Fact]
    public async Task A_dry_run_of_a_delete_that_clears_refuses_nothing_unless_another_tenants_row_would()
    {
        await using var database = await Start();
        var berth = await Seed(database, CdBerth.Named("north"));
        var barge = await Seed(database, CdBarge.At("ada", berth));
        var harbour = await Seed(database, CdHarbour.Named("bay"));
        using (TenantInFlight.Use(Globex))
        {
            await CdSkiff.At(harbour).Save(cancellationToken: Token);
        }

        using var tenant = TenantInFlight.Use(Acme);
        var clears = await GeneratedOperations.TryRemove<CdBerth>("Delete", null, berth.Id, version: null, static x => x.Delete(), Token);
        var refuses = await GeneratedOperations.TryRemove<CdHarbour>("Delete", null, harbour.Id, version: null, static x => x.Delete(), Token);

        database.Context.ChangeTracker.Clear();
        Assert.Empty(clears);
        Assert.Single(refuses);
        Assert.Equal(berth.Id, (await database.Context.Set<CdBarge>().SingleAsync(b => b.Id == barge.Id, Token)).MooredAt?.Key);
    }

    [Fact]
    public async Task ClearsOnDelete_on_a_target_nobody_names_deletes_it_and_raises_no_update()
    {
        await using var database = await Start();
        var berth = await Seed(database, CdBerth.Named("north"));
        using var events = Events.Fake();

        await GeneratedModelWrites.Delete<CdBerth>(berth.Id, version: null, static x => x.Delete(), cancellationToken: Token);

        Assert.Equal(0, await Count<CdBerth>(database));
        events.Raised<CdBargeUpdated>().None();
        events.Raised<CdTugUpdated>().None();
    }

    [Fact]
    public async Task A_reference_that_does_not_clear_beside_one_that_does_refuses_and_nothing_is_cleared()
    {
        await using var database = await Start();
        var berth = await Seed(database, CdBerth.Named("north"));
        await Seed(database, CdBarge.At("ada", berth));
        await Seed(database, CdCrane.At(berth));
        using var events = Events.Fake();

        var refused = await Assert.ThrowsAsync<InUse>(
            () => GeneratedModelWrites.Delete<CdBerth>(berth.Id, version: null, static x => x.Delete(), cancellationToken: Token));

        database.Context.ChangeTracker.Clear();
        Assert.Equal(SentenceOf<CdCrane>(database), Assert.Single(refused.Failures).Message);
        Assert.Equal(berth.Id, (await database.Context.Set<CdBarge>().SingleAsync(Token)).MooredAt?.Key);
        events.Raised<CdBargeUpdated>().None();
    }

    [Fact]
    public async Task ExecuteDelete_on_a_target_of_a_clearing_reference_is_refused_up_front()
    {
        await using var database = await Start();
        await Seed(database, CdBerth.Named("north"));

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(
            () => CdBerth.Where(b => b.Name == "north").ExecuteDelete(Token));

        Assert.Contains("ClearsOnDelete()", refused.Message, StringComparison.Ordinal);
        Assert.Equal(1, await Count<CdBerth>(database));
    }

    [Fact]
    public async Task ClearsOnDelete_clears_only_the_tenants_own_rows_and_another_tenants_row_refuses_the_delete()
    {
        await using var database = await Start();
        var harbour = await Seed(database, CdHarbour.Named("bay"));
        CdSkiff acme, globex;
        using (TenantInFlight.Use(Acme))
        {
            acme = CdSkiff.At(harbour);
            await acme.Save(cancellationToken: Token);
        }

        using (TenantInFlight.Use(Globex))
        {
            globex = CdSkiff.At(harbour);
            await globex.Save(cancellationToken: Token);
        }

        InUse refused;
        using (TenantInFlight.Use(Acme))
        {
            refused = await Assert.ThrowsAsync<InUse>(
                () => GeneratedModelWrites.Delete<CdHarbour>(harbour.Id, version: null, static x => x.Delete(), cancellationToken: Token));
        }

        using (TenantInFlight.Use(Globex))
        {
            globex.Leave();
            await globex.Save(cancellationToken: Token);
        }

        using (TenantInFlight.Use(Acme))
        {
            await GeneratedModelWrites.Delete<CdHarbour>(harbour.Id, version: null, static x => x.Delete(), cancellationToken: Token);
        }

        database.Context.ChangeTracker.Clear();
        var skiffs = await database.Context.Set<CdSkiff>().IgnoreQueryFilters().ToListAsync(Token);
        Assert.Equal(SentenceOf<CdSkiff>(database), Assert.Single(refused.Failures).Message);
        Assert.Equal(0, await Count<CdHarbour>(database));
        Assert.Equal(2, skiffs.Count);
        Assert.All(skiffs, s => Assert.Null(s.KeptAt));
    }

    [Fact]
    public async Task ClearsOnDelete_stays_a_NoAction_key_so_apps_see_no_migration()
    {
        await using var database = await Start();

        var key = database.Context.Model.FindEntityType(typeof(CdBarge))!.GetForeignKeys().Single(k => k.PrincipalEntityType.ClrType == typeof(CdBerth));

        Assert.Equal(DeleteBehavior.NoAction, key.DeleteBehavior);
        Assert.True(ReferenceClearing.Clears(key));
        Assert.False(ReferenceClearing.Clears(database.Context.Model.FindEntityType(typeof(CdCrane))!.GetForeignKeys().Single()));
    }

    [Fact]
    public void Saying_ClearsOnDelete_writes_no_migration_the_schema_is_the_same_either_way()
    {
        using var refusing = new ReferencedQuarryContext(
            OptionsLayout.LikeAddDbContext<ReferencedQuarryContext>().UseSqlite("Data Source=:memory:").Options);
        using var clearing = new ClearingQuarryContext(
            OptionsLayout.LikeAddDbContext<ClearingQuarryContext>().UseSqlite("Data Source=:memory:").Options);

        var (forward, back) = ValueObjectMappingDiff.Between(refusing, clearing);

        Assert.Empty(forward);
        Assert.Empty(back);
        Assert.Equal(refusing.Database.GenerateCreateScript(), clearing.Database.GenerateCreateScript());
    }

    [Fact]
    public void ClearsOnDelete_on_a_required_reference_is_refused_as_the_model_is_built()
    {
        using var context = new RequiredClearsContext(
            OptionsLayout.LikeAddDbContext<RequiredClearsContext>().UseSqlite("Data Source=:memory:").Options);

        var refused = Assert.Throws<InvalidOperationException>(() => context.GetService<IDesignTimeModel>().Model);

        Assert.Contains("RASK363", refused.Message, StringComparison.Ordinal);
        Assert.Contains("ExcavatorId", refused.Message, StringComparison.Ordinal);
    }

    // Not an async helper: the database binds the test that starts it, and an async helper's binding ends when it returns.
    private Task<TestDatabase> Start() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), cancellationToken: Token);

    private static async Task<T> Seed<T>(TestDatabase database, T aggregate)
        where T : class
    {
        database.Context.Add(aggregate);
        await database.Context.SaveChangesAsync(Token);
        database.Context.ChangeTracker.Clear();
        return aggregate;
    }

    private static Task<int> Count<T>(TestDatabase database)
        where T : class =>
        database.Context.Set<T>().IgnoreQueryFilters().CountAsync(Token);

    // The sentence the model says for the reference of T to the deleted row: Rask's own, naming T.
    private static string SentenceOf<T>(TestDatabase database) =>
        ReferencedDelete.SentenceFor(database.Context.Model.FindEntityType(typeof(T))!.GetForeignKeys()
            .Single(static k => BelongsToKeys.IsReference(k)));

    /// <summary>The quarry's model with a dig's nullable dump site said to clear, as an app opts in.</summary>
    private sealed class ClearingQuarryContext(DbContextOptions<ClearingQuarryContext> options) : DbContext(options)
    {
        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
            ModelRegistry.ApplyConventions(configurationBuilder);

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Quarry>();
            modelBuilder.Entity<Excavator>();
            var dig = modelBuilder.Entity<Dig>();
            modelBuilder.ApplyRaskConventions();
            dig.Reference(d => d.Excavator).OnDelete(DeleteBehavior.Restrict);
            dig.Reference(d => d.DumpedAt).ClearsOnDelete();
        }
    }

    /// <summary>The quarry's model with a dig's required excavator said to clear: the mistake RASK363 reports.</summary>
    private sealed class RequiredClearsContext(DbContextOptions<RequiredClearsContext> options) : DbContext(options)
    {
        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
            ModelRegistry.ApplyConventions(configurationBuilder);

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Quarry>();
            modelBuilder.Entity<Excavator>();
            var dig = modelBuilder.Entity<Dig>();
            modelBuilder.ApplyRaskConventions();
#pragma warning disable RASK363 // the mistake under test: the build-time error has a runtime backstop
            dig.Reference(d => d.Excavator).ClearsOnDelete();
#pragma warning restore RASK363
        }
    }
}
