using Microsoft.EntityFrameworkCore;

namespace Rask.Providers.E2E.Tests;

/// <summary>
///     A xebec opens its create and update with the generated requests: <c>base.Update(request)</c> merges its panniers by id.
/// </summary>
public sealed partial class Xebec : Aggregate<int>
{
    private Xebec() { } // EF materialization

    public string Name { get; private set; } = "";

    public HasMany<Pannier> Panniers { get; } = [];

    public static Task<Xebec> Create(CreateRequest r) => Create<Xebec>(r);

    public void Update(UpdateRequest r) => base.Update(r);
}

/// <summary>One pannier a xebec carries.</summary>
public sealed class Pannier : Entity<int>
{
    private Pannier() { } // EF materialization

    public string Goods { get; private set; } = "";

    public int Weight { get; private set; }
}

public sealed class DraftMergeDbContext(DbContextOptions<DraftMergeDbContext> options) : DbContext(options)
{
    public const string Schema = "rask_draft_merge";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : Schema);
        modelBuilder.Entity<Xebec>();
        modelBuilder.Entity<Pannier>();
        modelBuilder.ApplyRaskConventions(this);
    }
}

/// <summary>
///     The child-row merge of <c>base.Update(draft)</c> on every provider: a row with an id writes that child, a row without
///     one adds a child, a child no row names is deleted, and no rows at all keep every child.
/// </summary>
public abstract class DraftMergeParityTests(ProviderLeg leg) : ParityTests<DraftMergeDbContext>(leg)
{
    private protected override DraftMergeDbContext Open() => Leg.Open<DraftMergeDbContext>(o => new DraftMergeDbContext(o));

    [Fact]
    public async Task The_update_request_writes_a_named_row_adds_a_new_one_and_deletes_a_missing_one()
    {
        RequireServer();

        await OnTheSurface(async () =>
        {
            var xebec = await Xebec.Create(new() { Name = "Corsair", Panniers = [new() { Goods = "Salt", Weight = 10 }, new() { Goods = "Silk", Weight = 3 }] }, Ct);
            var request = await Xebec.UpdateRequest.Of(xebec.Id, Ct);
            request.Panniers.Single(static p => p.Goods == "Salt").Weight = 12;
            request.Panniers.RemoveAll(static p => p.Goods == "Silk");
            request.Panniers.Add(new() { Goods = "Spice", Weight = 2 });
            return await Xebec.Update(xebec.Id, request, Ct);
        });

        await using var db = Open();
        Assert.Equal(
            [("Salt", 12), ("Spice", 2)],
            (await db.Set<Pannier>().ToListAsync(Ct)).Select(static p => (p.Goods, p.Weight)).OrderBy(static p => p.Goods, StringComparer.Ordinal));
    }

    [Fact]
    public async Task An_Update_whose_request_says_no_rows_keeps_every_child()
    {
        RequireServer();

        await OnTheSurface(async () =>
        {
            var xebec = await Xebec.Create(new() { Name = "Corsair", Panniers = [new() { Goods = "Salt", Weight = 10 }, new() { Goods = "Silk", Weight = 3 }] }, Ct);
            return await Xebec.Update(xebec.Id, xebec.Version, new() { Name = "Privateer" }, Ct);
        });

        await using var db = Open();
        Assert.Equal("Privateer", await db.Set<Xebec>().Select(static x => x.Name).SingleAsync(Ct));
        Assert.Equal(2, await db.Set<Pannier>().CountAsync(Ct));
    }

    [Fact]
    public async Task A_row_named_by_its_id_writes_the_member_it_says_alone_and_an_empty_list_lets_every_child_go()
    {
        RequireServer();

        var xebec = await OnTheSurface(async () =>
        {
            var made = await Xebec.Create(new() { Name = "Corsair", Panniers = [new() { Goods = "Salt", Weight = 10 }] }, Ct);
            return await Xebec.Update(made.Id, new() { Panniers = [new() { Id = made.Panniers[0].Id, Weight = 12 }] }, Ct);
        });
        var written = (xebec.Name, xebec.Panniers[0].Goods, xebec.Panniers[0].Weight);
        await OnTheSurface(() => Xebec.Update(xebec.Id, new() { Panniers = [] }, Ct));

        await using var db = Open();
        Assert.Equal(("Corsair", "Salt", 12), written);
        Assert.Equal((1, 0), (await db.Set<Xebec>().CountAsync(Ct), await db.Set<Pannier>().CountAsync(Ct)));
    }
}

// Db.Configure is process-wide, so the SQLite leg runs in a collection that runs alone, as the servers' do.
[Collection(SqlServerCollection.Name)]
public sealed class SqliteDraftMergeParityTests() : DraftMergeParityTests(ProviderLeg.Sqlite("draft-merge"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerDraftMergeParityTests() : DraftMergeParityTests(ProviderLeg.SqlServer("rask_e2e_draft_merge"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresDraftMergeParityTests() : DraftMergeParityTests(ProviderLeg.Postgres(DraftMergeDbContext.Schema));
