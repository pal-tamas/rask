using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>What a pump pours.</summary>
public enum PumpFuel
{
    Diesel,

    [Display(Name = "AdBlue")]
    Urea,

    Petrol,
}

/// <summary>An enum held as a value object: one member over <see cref="Value" />, with a rule of its own.</summary>
public sealed partial record PumpFuelKind(PumpFuel Value) : Value
{
    public const string Unknown = "Choose a fuel the pump knows.";

    protected override IEnumerable<Problem> Rules()
    {
        if (!Enum.IsDefined(Value))
        {
            yield return Problem.Whole(Unknown);
        }
    }
}

/// <summary>A pump that pours one fuel, written through its factory and its generated Update.</summary>
public sealed partial class Pump : Aggregate<int>
{
    private Pump() { }

    public PumpFuelKind Fuel { get; private set; }

    public PumpFuelKind? Spare { get; private set; }

    public void Update(UpdateRequest r) => base.Update(r);

    public static Pump Pouring(PumpFuel fuel, PumpFuel? spare = null) =>
        new() { Fuel = PumpFuelKind.Create(fuel, nameof(Fuel)), Spare = PumpFuelKind.CreateOptional(spare, nameof(Spare)) };
}

/// <summary>
/// An enum as a value object is one member over <see cref="Value" />: one column of the enum's own type, queried by
/// its value, and refusing a value that is none of its members.
/// </summary>
public sealed class EnumValueObjectTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task An_enum_value_object_is_one_column_of_the_enum_and_round_trips()
    {
        await using var database = await StartDatabaseAsync();
        var token = TestContext.Current.CancellationToken;
        var pump = Pump.Pouring(PumpFuel.Urea, spare: PumpFuel.Petrol);
        await pump.Save(cancellationToken: token);

        var stored = await database.Load<Pump>(pump.Id, token);
        var urea = await database.Context.Set<Pump>().CountAsync(p => p.Fuel.Value == PumpFuel.Urea, token);

        Assert.Equal((PumpFuel.Urea, PumpFuel.Petrol), (stored!.Fuel.Value, stored.Spare!.Value));
        Assert.Equal(1, urea);
        var column = database.Context.Model.FindEntityType(typeof(Pump))!.FindProperty(nameof(Pump.Fuel))!;
        Assert.Equal(typeof(PumpFuel), column.GetValueConverter()!.ProviderClrType);
        Assert.DoesNotContain(database.Context.Model.FindEntityType(typeof(Pump))!.GetComplexProperties(), p => p.Name == nameof(Pump.Fuel));
    }

    [Fact]
    public void An_enum_value_object_refuses_a_value_that_is_not_one_of_its_members()
    {
        var refused = PumpFuelKind.TryCreate((PumpFuel)42, out _, out var problems);

        var urea = PumpFuelKind.Create(PumpFuel.Urea).ToString();

        Assert.False(refused);
        Assert.Equal([PumpFuelKind.Unknown], problems.Select(p => p.Message));
        Assert.Equal("Urea", urea);
    }

    [Fact]
    public async Task A_pump_is_written_through_its_generated_update()
    {
        await using var database = await StartDatabaseAsync();
        var token = TestContext.Current.CancellationToken;
        var pump = Pump.Pouring(PumpFuel.Diesel, spare: PumpFuel.Urea);
        await pump.Save(cancellationToken: token);

        await Pump.Update(pump.Id, PumpFuelKind.Create(PumpFuel.Petrol), cancellationToken: token);

        var stored = await database.Load<Pump>(pump.Id, token);
        Assert.Equal(PumpFuel.Petrol, stored!.Fuel.Value);
        Assert.Null(stored.Spare);
    }

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
