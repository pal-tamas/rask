using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Rask.Providers.E2E.Tests;

/// <summary>A package kept in code: an id with a code, one retired.</summary>
public sealed partial record ParityPackage : Code
{
    [Display(Name = "Doboz")]
    public static readonly ParityPackage Box = new(1, "D");

    [Display(Name = "Bag")]
    public static readonly ParityPackage Urea = new(2, "U");

    [Retired]
    public static readonly ParityPackage Crate = new(3, "L");
}

/// <summary>A kind stored as its letter.</summary>
public sealed partial record ParityKind : Code<string>
{
    public static readonly ParityKind Amending = new("H");

    public static readonly ParityKind SelfCheck = new("O");
}

/// <summary>A parcel: one package, a kind or none.</summary>
public sealed class ParityParcel
{
    public int Id { get; set; }

    public ParityPackage Package { get; set; } = ParityPackage.Box;

    public ParityKind? Kind { get; set; }
}

public sealed class CodeParityDbContext(DbContextOptions<CodeParityDbContext> options) : DbContext(options)
{
    public const string Schema = "rask_codes";

    public DbSet<ParityParcel> Parcels => Set<ParityParcel>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : Schema);
        modelBuilder.Entity<ParityParcel>();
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
        db.Parcels.Add(new ParityParcel { Package = ParityPackage.Urea, Kind = ParityKind.SelfCheck });

        await db.SaveChangesAsync(Ct);

        await using var read = Open();
        var parcel = await read.Parcels.SingleAsync(Ct);
        Assert.Same(ParityPackage.Urea, parcel.Package);
        Assert.Same(ParityKind.SelfCheck, parcel.Kind);
    }

    [Fact]
    public async Task Equality_and_Contains_are_answered_by_the_database()
    {
        RequireServer();
        await using var db = Open();
        db.Parcels.AddRange(
            new ParityParcel { Package = ParityPackage.Box },
            new ParityParcel { Package = ParityPackage.Urea, Kind = ParityKind.Amending },
            new ParityParcel { Package = ParityPackage.Urea });
        await db.SaveChangesAsync(Ct);
        ParityPackage[] wanted = [ParityPackage.Box, ParityPackage.Crate];

        var counted = (
            await db.Parcels.CountAsync(f => f.Package == ParityPackage.Urea, Ct),
            await db.Parcels.CountAsync(f => f.Package != ParityPackage.Urea, Ct),
            await db.Parcels.CountAsync(f => wanted.Contains(f.Package), Ct),
            await db.Parcels.CountAsync(f => f.Kind == ParityKind.Amending, Ct));

        Assert.Equal((2, 1, 1, 1), counted);
    }

    [Fact]
    public async Task A_stored_value_the_code_no_longer_declares_is_read_as_unknown()
    {
        RequireServer();
        await using var db = Open();
        db.Parcels.Add(new ParityParcel { Package = ParityPackage.Box });
        await db.SaveChangesAsync(Ct);
        ParityPackage gone;
        using (GeneratedValueRules.Loading())
        {
            gone = ParityPackage.Create(77);
        }

        await db.Parcels.ExecuteUpdateAsync(s => s.SetProperty(f => f.Package, gone), Ct);
        await using var read = Open();
        var parcel = await read.Parcels.SingleAsync(Ct);

        Assert.Equal((false, 77), (parcel.Package.IsKnown, parcel.Package.Value));
    }

    private protected override CodeParityDbContext Open() => Leg.Open<CodeParityDbContext>(options => new(options));
}

public sealed class SqliteCodeParityTests() : CodeParityTests(ProviderLeg.Sqlite("codes"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerCodeParityTests() : CodeParityTests(ProviderLeg.SqlServer("rask_e2e_codes"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresCodeParityTests() : CodeParityTests(ProviderLeg.Postgres(CodeParityDbContext.Schema));
