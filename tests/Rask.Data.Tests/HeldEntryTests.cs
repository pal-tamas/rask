using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>
///     A <c>References</c> to an entity inside another aggregate — a fill held by one entry of a claim: a typed-id column with a
///     foreign key to the child's table that never cascades and is indexed, saved and read like a reference to an aggregate,
///     asked about by the tenant check, named by the rules and the lifecycle event, and read through the read face.
/// </summary>
public sealed class HeldEntryTests : IDisposable
{
    private static readonly Guid Acme = new("7b2e1d4f-3c8a-4f0b-9d2c-0000000000a1");
    private static readonly Guid Globex = new("7b2e1d4f-3c8a-4f0b-9d2c-0000000000b2");

    private readonly InMemorySqlite _sqlite = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task A_reference_to_a_child_is_a_nullable_indexed_foreign_key_to_its_table_that_never_cascades()
    {
        await using var database = await Start();
        var fill = database.Context.Model.FindEntityType(typeof(ClaimedFill))!;

        var key = Assert.Single(fill.GetForeignKeys(), static k => k.PrincipalEntityType.ClrType == typeof(ClaimEntry));

        var column = Assert.Single(key.Properties);
        Assert.Equal("HeldById", column.Name);
        Assert.Equal(typeof(ClaimEntryId?), column.ClrType);
        Assert.False(key.IsRequired);
        Assert.Equal(DeleteBehavior.NoAction, key.DeleteBehavior);
        Assert.Null(key.PrincipalToDependent);
        Assert.NotNull(fill.FindIndex(key.Properties));
    }

    [Fact]
    public async Task A_reference_to_a_child_is_saved_as_its_id_read_back_and_compared_in_a_query()
    {
        await using var database = await Start();
        var entry = await Claimed(Acme, 30m);

        using (TenantInFlight.Use(Acme))
        {
            var fill = ClaimedFill.Of(30m);
            fill.HoldFor(entry);
            await fill.Save(cancellationToken: Token);
            database.Context.ChangeTracker.Clear();

            var stored = await database.Context.Set<ClaimedFill>().AsNoTracking().FirstAsync(f => f.Id == fill.Id, Token);
            var held = await database.Context.Set<ClaimedFill>().CountAsync(f => f.HeldBy == entry, Token);

            Assert.Equal(entry, stored.HeldBy?.Id);
            Assert.Equal(1, held);
        }
    }

    [Fact]
    public async Task The_read_face_includes_the_child_a_reference_names()
    {
        await using var database = await Start();
        var entry = await Claimed(Acme, 30m);

        using (TenantInFlight.Use(Acme))
        {
            var fill = ClaimedFill.Of(30m);
            fill.HoldFor(entry);
            await fill.Save(cancellationToken: Token);

            var row = await ClaimedFill.Include(f => f.HeldBy).First(Token);

            Assert.Equal(30m, row.HeldBy!.Litres);
        }
    }

    [Fact]
    public async Task A_reference_to_another_tenants_child_is_refused_under_the_reference()
    {
        await using var database = await Start();
        var entry = await Claimed(Globex, 30m);

        using (TenantInFlight.Use(Acme))
        {
            var fill = ClaimedFill.Of(30m);
            fill.HoldFor(entry);

            var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => fill.Save(cancellationToken: Token));

            Assert.True(refused.Errors.ContainsKey("HeldBy"));
            Assert.Equal(0, await ClaimedFill.Count(cancellationToken: Token));
        }
    }

    [Fact]
    public async Task A_held_fill_refuses_a_change_but_lets_its_hold_go()
    {
        await using var database = await Start();
        var entry = await Claimed(Acme, 30m);
        var id = await Held(entry);

        using (TenantInFlight.Use(Acme))
        {
            var corrected = (await ClaimedFill.Find(id, cancellationToken: Token))!;
            corrected.Correct(45m);
            var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => corrected.Save(cancellationToken: Token));
            database.Context.ChangeTracker.Clear();
            var released = (await ClaimedFill.Find(id, cancellationToken: Token))!;
            released.Release();
            await released.Save(cancellationToken: Token);

            Assert.Equal(ClaimedFill.Kept, Assert.Single(refused.Failures).Message);
            Assert.Null((await ClaimedFill.Find(id, cancellationToken: Token))!.HeldBy);
        }
    }

    [Fact]
    public async Task Holding_a_fill_is_named_in_its_lifecycle_event_as_the_reference()
    {
        await using var database = await Start();
        var entry = await Claimed(Acme, 30m);

        using (TenantInFlight.Use(Acme))
        {
            var fill = ClaimedFill.Of(30m);
            database.Context.Add(fill);
            await database.Context.SaveChangesAsync(Token);
            using var events = Events.Fake();

            fill.HoldFor(entry);
            await database.Context.SaveChangesAsync(Token);

            var changed = events.Raised<ClaimedFillUpdated>().Only().Changed;
            Assert.Equal(["HeldBy"], changed.Members);
            Assert.True(changed.Has(f => f.HeldBy));
            Assert.False(changed.Has(f => f.Litres));
        }
    }

    [Fact]
    public async Task Withdrawing_an_entry_a_fill_is_held_by_is_refused_and_the_entry_stays()
    {
        await using var database = await Start();
        var entry = await Claimed(Acme, 30m);
        await Held(entry);

        using (TenantInFlight.Use(Acme))
        {
            var file = await ClaimFile.All.First(Token);
            var claim = (await ClaimFile.Find(file.Id, cancellationToken: Token))!;
            claim.Withdraw(entry);

            var refused = await Assert.ThrowsAsync<InUse>(() => claim.Save(cancellationToken: Token));
            database.Context.ChangeTracker.Clear();

            Assert.Equal(ClaimEntry.InUse, Assert.Single(refused.Failures).Message);
            Assert.Single((await ClaimFile.Find(file.Id, cancellationToken: Token))!.Entries);
        }
    }

    // A claim of the tenant's with one entry: the entry's id.
    private static async Task<ClaimEntryId> Claimed(Guid tenant, decimal litres)
    {
        using (TenantInFlight.Use(tenant))
        {
            var file = ClaimFile.For("2026-Q3");
            var entry = file.Claim(litres);
            await file.Save(cancellationToken: Token);
            return entry.Id;
        }
    }

    // An Acme fill held by the entry: the fill's id.
    private static async Task<Guid> Held(ClaimEntryId entry)
    {
        using (TenantInFlight.Use(Acme))
        {
            var fill = ClaimedFill.Of(30m);
            fill.HoldFor(entry);
            await fill.Save(cancellationToken: Token);
            return fill.Id;
        }
    }

    private Task<TestDatabase> Start() => TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
