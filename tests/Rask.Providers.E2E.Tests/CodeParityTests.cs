using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Rask.Providers.E2E.Tests;

/// <summary>A fuel kept in code: an id with a code, one retired.</summary>
public sealed partial record ParityFuel : Code
{
    [Display(Name = "Gázolaj")]
    public static readonly ParityFuel Diesel = new(1, "D");

    [Display(Name = "AdBlue")]
    public static readonly ParityFuel Urea = new(2, "U");

    [Retired]
    public static readonly ParityFuel Leaded = new(3, "L");
}

/// <summary>A kind stored as its letter.</summary>
public sealed partial record ParityKind : Code<string>
{
    public static readonly ParityKind Amending = new("H");

    public static readonly ParityKind SelfCheck = new("O");
}

/// <summary>A fueling: one fuel, a kind or none.</summary>
public sealed class ParityFueling
{
    public int Id { get; set; }

    public ParityFuel Fuel { get; set; } = ParityFuel.Diesel;

    public ParityKind? Kind { get; set; }
}

public sealed class CodeParityDbContext(DbContextOptions<CodeParityDbContext> options) : DbContext(options)
{
    public const string Schema = "rask_codes";

    public DbSet<ParityFueling> Fuelings => Set<ParityFueling>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : Schema);
        modelBuilder.Entity<ParityFueling>();
    }
}

/// <summary>
///     A code is its stored value in a column on every provider: written and read back, compared and listed with
///     <c>Contains</c> in SQL, and a value the code no longer declares read as unknown rather than failing the read.
/// </summary>
public abstract class CodeParityTests(ProviderLeg leg) : ParityTests<CodeParityDbContext>(leg)
{
    [Fact]
    public async Task A_code_round_trips_as_its_stored_value()
    {
        RequireServer();
        await using var db = Open();
        db.Fuelings.Add(new ParityFueling { Fuel = ParityFuel.Urea, Kind = ParityKind.SelfCheck });

        await db.SaveChangesAsync(Ct);

        await using var read = Open();
        var fueling = await read.Fuelings.SingleAsync(Ct);
        Assert.Same(ParityFuel.Urea, fueling.Fuel);
        Assert.Same(ParityKind.SelfCheck, fueling.Kind);
    }

    [Fact]
    public async Task Equality_and_Contains_are_answered_by_the_database()
    {
        RequireServer();
        await using var db = Open();
        db.Fuelings.AddRange(
            new ParityFueling { Fuel = ParityFuel.Diesel },
            new ParityFueling { Fuel = ParityFuel.Urea, Kind = ParityKind.Amending },
            new ParityFueling { Fuel = ParityFuel.Urea });
        await db.SaveChangesAsync(Ct);
        ParityFuel[] wanted = [ParityFuel.Diesel, ParityFuel.Leaded];

        var counted = (
            await db.Fuelings.CountAsync(f => f.Fuel == ParityFuel.Urea, Ct),
            await db.Fuelings.CountAsync(f => f.Fuel != ParityFuel.Urea, Ct),
            await db.Fuelings.CountAsync(f => wanted.Contains(f.Fuel), Ct),
            await db.Fuelings.CountAsync(f => f.Kind == ParityKind.Amending, Ct));

        Assert.Equal((2, 1, 1, 1), counted);
    }

    [Fact]
    public async Task A_stored_value_the_code_no_longer_declares_is_read_as_unknown()
    {
        RequireServer();
        await using var db = Open();
        db.Fuelings.Add(new ParityFueling { Fuel = ParityFuel.Diesel });
        await db.SaveChangesAsync(Ct);
        ParityFuel gone;
        using (GeneratedValueRules.Loading())
        {
            gone = ParityFuel.Create(77);
        }

        await db.Fuelings.ExecuteUpdateAsync(s => s.SetProperty(f => f.Fuel, gone), Ct);
        await using var read = Open();
        var fueling = await read.Fuelings.SingleAsync(Ct);

        Assert.Equal((false, 77), (fueling.Fuel.IsKnown, fueling.Fuel.Value));
    }

    private protected override CodeParityDbContext Open() => Leg.Open<CodeParityDbContext>(options => new(options));
}

public sealed class SqliteCodeParityTests() : CodeParityTests(ProviderLeg.Sqlite("codes"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerCodeParityTests() : CodeParityTests(ProviderLeg.SqlServer("rask_e2e_codes"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresCodeParityTests() : CodeParityTests(ProviderLeg.Postgres(CodeParityDbContext.Schema));
