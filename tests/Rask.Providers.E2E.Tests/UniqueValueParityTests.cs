using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Providers.E2E.Tests;

/// <summary>A ferry's name: a text of one value, unique within the agency.</summary>
public sealed partial record FerryName(string Value) : Text(Value, MaxLength: 40), Unique<Agency>;

/// <summary>A ferry's callsign: unique within the agency too.</summary>
public sealed partial record FerryCallsign(string Value) : Text(Value, MaxLength: 40), Unique<Agency>;

/// <summary>Whether a ferry is in port.</summary>
public enum FerryState
{
    Docked,
    Sailing,
}

/// <summary>The slip of the harbour a ferry is bound for: only the agency's ferries at sea hold one of their own.</summary>
public sealed partial record SailingSlip(int Value) : Integer(Value), Unique<Agency>, UniqueWhen<Ferry>
{
    public static Expression<Func<Ferry, bool>> When => f => f.State == FerryState.Sailing;
}

/// <summary>
///     An agency's ferry: its name unique within the agency, its callsign (optional) too, and its slip among the agency's
///     ferries at sea.
/// </summary>
public sealed class Ferry : Aggregate<Guid>, IBelongsTo<Agency>
{
    private Ferry() { }

    public Guid? TenantId { get; private set; }

    public FerryName Name { get; private set; }

    public FerryCallsign? Callsign { get; private set; }

    public FerryState State { get; private set; }

    public SailingSlip Slip { get; private set; }

    public static Ferry Named(string name, int slip = 0, FerryState state = FerryState.Docked, string? callsign = null) =>
        new() { Name = FerryName.Create(name), Slip = SailingSlip.Create(slip), State = state, Callsign = callsign is null ? null : FerryCallsign.Create(callsign) };

    public static void Configure(EntityTypeBuilder<Ferry> builder) =>
        builder.Property(ferry => ferry.TenantId).HasConversion<string>().HasMaxLength(64);
}

/// <summary>
///     The ferries alone, mapped as the generated model registry maps each unique property — a value object saying
///     <c>Unique&lt;…&gt;</c> as any value object's — then the index declared and made once the tenant column is in the model.
/// </summary>
public sealed class FerryDbContext(DbContextOptions<FerryDbContext> options) : DbContext(options), ITenantScoped
{
    public const string Schema = "rask_unique_values";

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        if (string.Equals(Database.ProviderName, "Npgsql.EntityFrameworkCore.PostgreSQL", StringComparison.Ordinal))
        {
            modelBuilder.HasDefaultSchema(Schema);
        }

        modelBuilder.Entity<Ferry>(b =>
        {
            Ferry.Configure(b);
            ValueObjectColumn.Map<FerryName, string>(b.Property(f => f.Name), v => v.Value, new ValueFacets(MaxLength: 40));
            ValueObjectColumn.Map<FerryCallsign, string>(b.Property(f => f.Callsign), v => v.Value, new ValueFacets(MaxLength: 40));
            ValueObjectColumn.Map(b.Property(f => f.Slip), (SailingSlip v) => v.Value);
            UniqueIndexes.Declare(b, nameof(Ferry.Name), display: null, members: [], within: [typeof(ITenant)], rows: null, condition: null);
            UniqueIndexes.Declare(b, nameof(Ferry.Callsign), display: null, members: [], within: [typeof(ITenant)], rows: null, condition: null);
            UniqueIndexes.Declare(b, nameof(Ferry.Slip), display: null, members: [], within: [typeof(ITenant)], rows: SailingSlip.When, condition: "SailingSlip.When");
        });
        modelBuilder.ApplyRaskConventions(this);
        UniqueIndexes.Apply(modelBuilder);
    }
}

/// <summary>
///     A <c>Unique&lt;Tenant&gt;</c> value holds on every provider as their types say: a
///     value the tenant already has is refused under its field in the sentence of the type's name, another tenant's is free,
///     a row holding none never clashes, and a value's <c>UniqueWhen&lt;T&gt;</c> keeps the rows it does not hold out of the index.
/// </summary>
public abstract class UniqueValueParityTests(ProviderLeg leg) : ParityTests<FerryDbContext>(leg)
{
    private static readonly Guid Acme = new("0f9d5a3c-7c1e-4d52-9a54-2b6f1f0c8e11");
    private static readonly Guid Globex = new("a1b2c3d4-0000-4000-8000-00000000beef");

    [Fact]
    public async Task A_name_the_tenant_already_holds_is_refused_under_its_field_in_the_sentence_of_the_type()
    {
        RequireServer();
        await SaveAsync(Acme, Ferry.Named("Sirius"));

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => SaveAsync(Acme, Ferry.Named("Sirius")));

        Assert.Equal(["Name"], Assert.Single(refused.Failures).Fields);
        Assert.Equal(["A ferry with this name already exists."], refused.Errors["Name"]);
    }

    [Fact]
    public async Task A_name_only_another_tenant_holds_is_saved()
    {
        RequireServer();
        await SaveAsync(Acme, Ferry.Named("Sirius", callsign: "S-1"));

        await SaveAsync(Globex, Ferry.Named("Sirius", callsign: "S-1"));

        Assert.Equal(2, await CountAsync());
    }

    [Fact]
    public async Task Ferries_with_no_callsign_never_clash_over_it()
    {
        RequireServer();
        await SaveAsync(Acme, Ferry.Named("Sirius"));

        await SaveAsync(Acme, Ferry.Named("Vega"));

        Assert.Equal(2, await CountAsync());
    }

    [Fact]
    public async Task Only_the_ferries_the_condition_keeps_clash_over_a_slip()
    {
        RequireServer();
        await SaveAsync(Acme, Ferry.Named("Sirius", slip: 3));
        await SaveAsync(Acme, Ferry.Named("Vega", slip: 3));
        await SaveAsync(Acme, Ferry.Named("Altair", slip: 3, state: FerryState.Sailing));

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(
            () => SaveAsync(Acme, Ferry.Named("Deneb", slip: 3, state: FerryState.Sailing)));

        Assert.Equal(["Slip"], Assert.Single(refused.Failures).Fields);
        Assert.Equal(3, await CountAsync());
    }

    private protected override FerryDbContext Open() => Leg.Open<FerryDbContext>(static o => new FerryDbContext(o));

    private async Task SaveAsync(Guid tenant, Ferry ferry)
    {
        await using var db = Open();
        using (TenantInFlight.Use(tenant))
        {
            db.Add(ferry);
            await db.SaveChangesAsync(Ct);
        }
    }

    private async Task<int> CountAsync()
    {
        await using var db = Open();
        using (TenantInFlight.Across())
        {
            return await db.Set<Ferry>().CountAsync(Ct);
        }
    }
}

public sealed class SqliteUniqueValueParityTests() : UniqueValueParityTests(ProviderLeg.Sqlite("unique-values"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerUniqueValueParityTests() : UniqueValueParityTests(ProviderLeg.SqlServer("rask_e2e_unique_values"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresUniqueValueParityTests() : UniqueValueParityTests(ProviderLeg.Postgres(FerryDbContext.Schema));
