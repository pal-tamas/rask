using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rask.Cqrs;

namespace Rask.Data.Tests;

/// <summary>A one-value value object held inside another.</summary>
public sealed record HarborPin(string Value);

/// <summary>A value object of several values held inside another: two levels down from the aggregate.</summary>
public sealed record HarborBerth(string Dock, string? Note);

/// <summary>A value object of several values that is only ever held where it must be there.</summary>
public sealed record HarborGate(string Code, int Lane);

/// <summary>
/// A value object of several values, written as a plain class on <see cref="ValueObject" />: text and a number that
/// may be empty, and text that may not.
/// </summary>
public sealed class HarborAddress : ValueObject
{
    public const string OutOfRange = "A door is numbered 1 to 99.";

    private HarborAddress() { }

    public string Street { get; private set; } = "";

    public string? Floor { get; private set; }

    [Range(1, 99, ErrorMessage = OutOfRange)]
    public int? Door { get; private set; }

    public HarborPin? Pin { get; private set; }

    public bool? Lit { get; private set; }

    public HarborBerth Berth { get; private set; } = new("", null);

    public static HarborAddress Of(string street, string? floor, int? door, string? pin, HarborBerth berth) =>
        new() { Street = street, Floor = floor, Door = door, Pin = pin is null ? null : new HarborPin(pin), Berth = berth };

    protected override IEnumerable<object?> EqualityComponents()
    {
        yield return Street;
        yield return Floor;
        yield return Door;
        yield return Pin;
        yield return Lit;
        yield return Berth;
    }
}

/// <summary>An aggregate holding one value object that must be there and one that may be absent.</summary>
public sealed class Harbor : Aggregate<int>, IUpdatable, IDeletable
{
    private Harbor() { }

    public string Name { get; private set; } = "";

    public HarborAddress Address { get; private set; } = HarborAddress.Of("", null, null, null, new("", null));

    public HarborBerth? Spare { get; private set; }

    public HarborAddress? Annex { get; private set; }

    public HarborGate Gate { get; private set; } = new("G", 1);

    public static Harbor Full(string name) =>
        new()
        {
            Name = name,
            Address = HarborAddress.Of("1 Quay", "2", 7, "P-1", new HarborBerth("D1", "deep")),
            Spare = new HarborBerth("S9", "shallow"),
        };

    public void MoveTo(HarborAddress address) => Address = address;

    public static void Configure(EntityTypeBuilder<Harbor> builder) => builder.ToTable("Harbors");
}

/// <summary>
/// The update is the whole state: what the generated Update is given is what the row holds — a value object it is
/// given stored member by member, one it is not given cleared whole.
/// </summary>
public sealed class ModelIsTheTruthTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task An_update_stores_each_member_of_a_value_object_and_clears_an_optional_one_it_is_not_given()
    {
        await using var database = await StartDatabaseAsync();
        var id = await SaveAsync(Harbor.Full("Szeged"));
        var emptied = HarborAddress.Of("1 Quay", null, 7, null, new HarborBerth("D1", null));

        await Harbor.Update(id, name: "Szeged", address: emptied, gate: new HarborGate("G", 1), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("'1 Quay'|NULL|7|NULL|'D1'|NULL|NULL|NULL", await RowAsync(database, id));
        Assert.Null((await database.Load<Harbor>(id, TestContext.Current.CancellationToken))!.Spare);
    }

    [Fact]
    public async Task The_generated_update_refuses_an_attribute_on_a_value_objects_own_member_under_its_path()
    {
        await using var database = await StartDatabaseAsync();
        var id = await SaveAsync(Harbor.Full("Szeged"));
        var outOfRange = HarborAddress.Of("1 Quay", "2", 500, "P-1", new HarborBerth("D1", "deep"));

        var refused = await Assert.ThrowsAsync<RaskValidationException>(() => Harbor.Update(
            id, name: "Szeged", address: outOfRange, gate: new HarborGate("G", 1), cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(("Address.Door", HarborAddress.OutOfRange), FailureOf(refused));
        Assert.Equal("'1 Quay'|'2'|7|'P-1'|'D1'|'deep'|'S9'|'shallow'", await RowAsync(database, id));
    }

    [Fact]
    public async Task A_save_through_the_aggregates_method_refuses_a_value_objects_member_and_the_dry_run_names_it()
    {
        await using var database = await StartDatabaseAsync();
        var id = await SaveAsync(Harbor.Full("Szeged"));
        var outOfRange = HarborAddress.Of("1 Quay", null, 0, null, new HarborBerth("D1", null));
        var harbor = (await Harbor.Find(id, TestContext.Current.CancellationToken))!;
        harbor.MoveTo(outOfRange);

        var refused = await Assert.ThrowsAsync<RaskValidationException>(
            () => harbor.Save(cancellationToken: TestContext.Current.CancellationToken));
        var tried = await Harbor.DryRunUpdate(
            id, name: "Szeged", address: outOfRange, gate: new HarborGate("G", 1), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(("Address.Door", HarborAddress.OutOfRange), FailureOf(refused));
        Assert.Equal(("Address.Door", HarborAddress.OutOfRange), (tried.Single().Fields.Single(), tried.Single().Message));
        Assert.Equal("'1 Quay'|'2'|7|'P-1'|'D1'|'deep'|'S9'|'shallow'", await RowAsync(database, id));
    }

    [Fact]
    public async Task An_absent_optional_value_object_asks_none_of_its_members_and_a_present_one_asks_them_all()
    {
        await using var database = await StartDatabaseAsync();
        var id = await SaveAsync(Harbor.Full("Szeged"));
        var address = HarborAddress.Of("1 Quay", "2", 7, "P-1", new HarborBerth("D1", "deep"));

        var withoutAnnex = await Harbor.DryRunUpdate(
            id, name: "Szeged", address: address, gate: new HarborGate("G", 1), cancellationToken: TestContext.Current.CancellationToken);
        var withAnnex = await Harbor.DryRunUpdate(
            id, name: "Szeged", address: address, annex: HarborAddress.Of("2 Mole", null, 100, null, new HarborBerth("D2", null)),
            gate: new HarborGate("G", 1), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Empty(withoutAnnex);
        Assert.Equal(["Annex.Door"], withAnnex.Single().Fields);
    }

    private static (string Field, string Message) FailureOf(RaskValidationException refused) =>
        (refused.Failures.Single().Fields.Single(), refused.Failures.Single().Message);

    // Every value-object column as SQLite spells it, so NULL and '' cannot be mistaken for each other.
    private static async Task<string> RowAsync(TestDatabase database, int id) =>
        (await database.Context.Database
            .SqlQuery<string>($"""
                SELECT quote(Address_Street) || '|' || quote(Address_Floor) || '|' || quote(Address_Door) || '|' || quote(Address_Pin)
                    || '|' || quote(Address_Berth_Dock) || '|' || quote(Address_Berth_Note)
                    || '|' || quote(Spare_Dock) || '|' || quote(Spare_Note) AS Value
                FROM Harbors WHERE Id = {id}
                """)
            .ToListAsync(TestContext.Current.CancellationToken)).Single();

    private static async Task<int> SaveAsync(Harbor harbor)
    {
        await harbor.Save(cancellationToken: TestContext.Current.CancellationToken);
        return harbor.Id;
    }

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
