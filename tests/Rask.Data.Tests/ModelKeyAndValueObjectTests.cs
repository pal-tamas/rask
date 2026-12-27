using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests;

// Rask.Data's key convention leaves an integer key to the store's identity and marks every other key never
// generated, so the generated Create (or New) is what assigns it. Saved the way every write is — through a context.
public sealed partial class Coupon : Aggregate<int>
{
    public global::Rask.Values.Moment CreatedAt { get; }
    public global::Rask.Values.Moment UpdatedAt { get; }

    private Coupon() { }

    public string Code { get; private set; } = "";

    public static Task<Coupon> Create(CreateRequest r) => Create<Coupon>(r);

    public new void Delete() => base.Delete();
}

// An integer key the application assigns — a table numbered by something other than the store's identity.
public sealed partial class Chit : Aggregate<int>
{
    public global::Rask.Values.Moment CreatedAt { get; }
    public global::Rask.Values.Moment UpdatedAt { get; }

    private Chit() { }

    public string Code { get; private set; } = "";

    public static Task<Chit> Create(CreateRequest r) => Create<Chit>(r);

    public void Recode(string code) => Code = code;

    public static void Configure(EntityTypeBuilder<Chit> builder) => builder.Property(v => v.Id).ValueGeneratedNever();

    public new void Delete() => base.Delete();
}

public readonly record struct ParcelId(Guid Value);

public readonly record struct LockerCode(string Value);

public sealed partial class Locker : Aggregate<LockerCode>
{
    public global::Rask.Values.Moment CreatedAt { get; }
    public global::Rask.Values.Moment UpdatedAt { get; }

    private Locker() { }

    public string Site { get; private set; } = "";

    public static Task<Locker> Create(CreateRequest r) => Create<Locker>(r);

    public void MoveTo(string site) => Site = site;

    public new void Delete() => base.Delete();
}

// Value objects the way RASK084 wants them — no public setters — so EF Core has to materialise them through
// private members; only a round trip shows it can.
public sealed partial class Parcel : Aggregate<ParcelId>
{
    public global::Rask.Values.Moment CreatedAt { get; }
    public global::Rask.Values.Moment UpdatedAt { get; }

    private Parcel() { }

    public string Label { get; private set; } = "";

    public DeliveryAddress Destination { get; private set; }

    public ParcelWeight Weight { get; private set; }

    public static Task<Parcel> Create(CreateRequest r) => Create<Parcel>(r);
    public void Update(UpdateRequest r) => base.Update(r);

    public new void Delete() => base.Delete();
}

// A private parameterless constructor and private setters.
public sealed record DeliveryAddress
{
    private DeliveryAddress() { }

    public string Street { get; private set; } = "";

    public string City { get; private set; } = "";

    public static DeliveryAddress Of(string street, string city) => new() { Street = street, City = city };
}

// A private constructor naming every property.
public sealed record ParcelWeight
{
    private ParcelWeight(decimal amount, string unit)
    {
        Amount = amount;
        Unit = unit;
    }

    public decimal Amount { get; private set; }

    public string Unit { get; private set; }

    public static ParcelWeight Of(decimal amount, string unit) => new(amount, unit);
}

public sealed class ModelKeyAndValueObjectTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));

    [Fact]
    public async Task An_integer_key_is_generated_by_the_store_on_insert()
    {
        await using var database = await StartDatabaseAsync();

        var first = await GeneratedDrafts.Unsaved(() => Coupon.Create(new() { Code = "SPRING" }));
        var second = await GeneratedDrafts.Unsaved(() => Coupon.Create(new() { Code = "SUMMER" }));
        database.Context.AddRange(first, second);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.True(first.Id > 0);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal("SUMMER", (await database.Load<Coupon>(second.Id, TestContext.Current.CancellationToken))!.Code);
    }

    [Fact]
    public async Task A_key_the_entity_assigns_is_the_key_inserted()
    {
        await using var database = await StartDatabaseAsync();

        database.Context.Add(await GeneratedDrafts.Unsaved(() => Locker.Create(new() { Id = new LockerCode("A-12"), Site = "Szeged" })));
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal("Szeged", (await database.Load<Locker>(new LockerCode("A-12"), TestContext.Current.CancellationToken))!.Site);
    }

    [Fact]
    public async Task The_key_convention_leaves_integer_keys_to_the_store_and_every_other_key_to_the_entity()
    {
        await using var database = await StartDatabaseAsync();

        ValueGenerated Of<TEntity>() =>
            database.Context.Model.FindEntityType(typeof(TEntity))!.FindPrimaryKey()!.Properties.Single().ValueGenerated;

        Assert.Equal(ValueGenerated.OnAdd, Of<Coupon>());
        Assert.Equal(ValueGenerated.Never, Of<Parcel>());
        Assert.Equal(ValueGenerated.Never, Of<Locker>());
    }

    [Fact]
    public async Task Value_objects_without_public_setters_round_trip_through_a_save_and_a_read()
    {
        await using var database = await StartDatabaseAsync();

        var parcel = await GeneratedDrafts.Unsaved(() => Parcel.Create(new() { Label = "fragile", Destination = DeliveryAddress.Of("1 Main St", "Szeged"), Weight = ParcelWeight.Of(2.5m, "kg") }));
        database.Context.Add(parcel);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var stored = (await database.Load<Parcel>(parcel.Id, TestContext.Current.CancellationToken))!;
        Assert.Equal("fragile", stored.Label);
        Assert.Equal("1 Main St", stored.Destination.Street);
        Assert.Equal("Szeged", stored.Destination.City);
        Assert.Equal(2.5m, stored.Weight.Amount);
        Assert.Equal("kg", stored.Weight.Unit);
    }

    // ---- the generated writes ------------------------------------------------------------------------
    // The key comes from what can produce one: the store's identity for an integer, the generated create itself for
    // a Guid or a strongly-typed id over one — and, for a key only the caller has (an integer Configure says is never
    // generated, a strongly-typed id over a string), from the caller, as the create's first parameter.

    [Fact]
    public async Task The_generated_create_leaves_an_integer_key_to_the_store()
    {
        await using var database = await StartDatabaseAsync();

        var first = await Coupon.Create(new() { Code = "SPRING" }, TestContext.Current.CancellationToken);
        var second = await Coupon.Create(new() { Code = "SUMMER" }, TestContext.Current.CancellationToken);

        Assert.True(first.Id > 0);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal("SUMMER", (await database.Load<Coupon>(second.Id, TestContext.Current.CancellationToken))!.Code);
    }

    [Fact]
    public async Task An_integer_key_the_application_assigns_is_inserted_under_the_id_the_caller_gives()
    {
        await using var database = await StartDatabaseAsync();

        var first = await Chit.Create(new() { Id = 1000, Code = "SPRING" }, TestContext.Current.CancellationToken);
        var second = await Chit.Create(new() { Id = 1001, Code = "SUMMER" }, TestContext.Current.CancellationToken);

        Assert.Equal((1000, 1001), (first.Id, second.Id));
        Assert.Equal("SPRING", (await database.Load<Chit>(1000, TestContext.Current.CancellationToken))!.Code);
        Assert.Equal("SUMMER", (await database.Load<Chit>(1001, TestContext.Current.CancellationToken))!.Code);
        Assert.Equal(
            ValueGenerated.Never,
            database.Context.Model.FindEntityType(typeof(Chit))!.FindPrimaryKey()!.Properties.Single().ValueGenerated);
    }

    [Fact]
    public async Task A_second_row_under_a_key_that_is_taken_is_refused_by_the_store_and_the_first_stays()
    {
        await using var database = await StartDatabaseAsync();
        await Chit.Create(new() { Id = 1000, Code = "SPRING" }, TestContext.Current.CancellationToken);

        var refused = await Assert.ThrowsAsync<DbUpdateException>(
            () => Chit.Create(new() { Id = 1000, Code = "SUMMER" }, TestContext.Current.CancellationToken));

        Assert.Contains("UNIQUE constraint failed: chits", refused.InnerException!.Message, StringComparison.Ordinal);
        Assert.Equal("SPRING", (await database.Load<Chit>(1000, TestContext.Current.CancellationToken))!.Code);
    }

    [Fact]
    public async Task A_key_given_as_zero_is_refused_at_the_save_and_no_row_is_written()
    {
        await using var database = await StartDatabaseAsync();

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Chit.Create(new() { Id = 0, Code = "SPRING" }, TestContext.Current.CancellationToken));

        Assert.Contains("'Chit' was added with its Id still at the default", refused.Message, StringComparison.Ordinal);
        Assert.Contains("Create(id, …)", refused.Message, StringComparison.Ordinal);
        Assert.Null(await database.Load<Chit>(0, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_key_nothing_can_produce_is_inserted_under_the_id_the_caller_gives()
    {
        await using var database = await StartDatabaseAsync();

        var created = await Locker.Create(new() { Id = new LockerCode("A-12"), Site = "Szeged" }, TestContext.Current.CancellationToken);

        Assert.Equal(new LockerCode("A-12"), created.Id);
        Assert.Equal("Szeged", (await database.Load<Locker>(new LockerCode("A-12"), TestContext.Current.CancellationToken))!.Site);
    }

    [Fact]
    public async Task A_strongly_typed_guid_key_is_assigned_by_the_generated_create()
    {
        await using var database = await StartDatabaseAsync();

        var first = await Parcel.Create(new() { Label = "first", Destination = Szeged(), Weight = Kilos() }, TestContext.Current.CancellationToken);
        var second = await Parcel.Create(new() { Label = "second", Destination = Szeged(), Weight = Kilos() }, TestContext.Current.CancellationToken);

        Assert.NotEqual(Guid.Empty, first.Id.Value);
        Assert.Equal(7, first.Id.Value.Version);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal("second", (await database.Load<Parcel>(second.Id, TestContext.Current.CancellationToken))!.Label);
    }

    [Fact]
    public async Task Value_objects_without_public_setters_round_trip_through_the_generated_create_and_update()
    {
        await using var database = await StartDatabaseAsync();
        var created = await Parcel.Create(new() { Label = "fragile", Destination = Szeged(), Weight = Kilos() }, TestContext.Current.CancellationToken);
        var stored = (await database.Load<Parcel>(created.Id, TestContext.Current.CancellationToken))!;

        await Parcel.Update(created.Id, created.Version, new() { Label = "fragile", Destination = DeliveryAddress.Of("1 Main St", "Debrecen"), Weight = ParcelWeight.Of(3m, "lb") }, TestContext.Current.CancellationToken);

        Assert.Equal(("1 Main St", "Szeged", 2.5m, "kg"), (stored.Destination.Street, stored.Destination.City, stored.Weight.Amount, stored.Weight.Unit));
        var updated = (await database.Load<Parcel>(created.Id, TestContext.Current.CancellationToken))!;
        Assert.Equal(("1 Main St", "Debrecen", 3m, "lb"), (updated.Destination.Street, updated.Destination.City, updated.Weight.Amount, updated.Weight.Unit));
    }

    private static DeliveryAddress Szeged() => DeliveryAddress.Of("1 Main St", "Szeged");

    private static ParcelWeight Kilos() => ParcelWeight.Of(2.5m, "kg");
}
