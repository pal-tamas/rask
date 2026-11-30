using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;
using Rask.Data;

namespace Rask.SQLite.EntityFrameworkCore.Tests;

/// <summary>The firms' model as it stood: a lorry's plate optional.</summary>
public sealed class PlateOptionalContext(DbContextOptions<PlateOptionalContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Firm>(Firm.Configure);
        modelBuilder.Entity<Lorry>(Lorry.Configure);
        modelBuilder.Entity<Lorry>().Property<string?>("Plate");
    }
}

/// <summary>The next model: the plate required — a change SQLite makes only by rebuilding the table.</summary>
public sealed class PlateRequiredContext(DbContextOptions<PlateRequiredContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Firm>(Firm.Configure);
        modelBuilder.Entity<Lorry>(Lorry.Configure);
        modelBuilder.Entity<Lorry>().Property<string>("Plate").IsRequired().HasDefaultValue("");
    }
}

/// <summary>
///     A migration SQLite runs by rebuilding a table keeps the tenant's foreign key Rask wrote on it — a key EF Core's model
///     does not hold, so the provider's rebuild would make the table without it.
/// </summary>
public sealed class TenantReferenceRebuildTests : IAsyncLifetime
{
    private readonly SqliteConnection _keeper = new($"Data Source=rask-tenant-rebuild-{Guid.NewGuid():N};Mode=Memory;Cache=Shared");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await _keeper.OpenAsync(Ct);

    public async ValueTask DisposeAsync()
    {
        CurrentRows.Reset();
        await _keeper.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task A_migration_that_rebuilds_a_tenants_table_keeps_its_reference_to_the_tenant()
    {
        CurrentRows.Use(new CurrentRow<FirmRead, string>(
            CurrentRowKind.Tenant, typeof(Firm), static key => row => row.Id == key, static row => row.Id));
        await using var before = new PlateOptionalContext(new DbContextOptionsBuilder<PlateOptionalContext>().UseRaskSqliteAt(_keeper.ConnectionString).Options);
        await using var after = new PlateRequiredContext(new DbContextOptionsBuilder<PlateRequiredContext>().UseRaskSqliteAt(_keeper.ConnectionString).Options);
        await before.Database.EnsureCreatedAsync(Ct);
        var created = await ReferencesOfLorriesAsync();

        var operations = after.GetService<IMigrationsModelDiffer>().GetDifferences(
            before.GetService<IDesignTimeModel>().Model.GetRelationalModel(), after.GetService<IDesignTimeModel>().Model.GetRelationalModel());
        var commands = after.GetService<IMigrationsSqlGenerator>().Generate(operations, after.GetService<IDesignTimeModel>().Model);
        await after.GetService<IMigrationCommandExecutor>().ExecuteNonQueryAsync(commands, after.GetService<IRelationalConnection>(), Ct);
        var rebuilt = await ReferencesOfLorriesAsync();

        Assert.Contains(created, static r => r.StartsWith("firms(", StringComparison.Ordinal));
        Assert.Contains(commands, static c => c.CommandText.Contains("ef_temp_lorries", StringComparison.Ordinal));
        Assert.Equal(created, rebuilt);
    }

    private async Task<List<string>> ReferencesOfLorriesAsync()
    {
        await using var command = _keeper.CreateCommand();
        command.CommandText = "SELECT \"table\" || '(' || \"to\" || ') <- ' || \"from\" FROM pragma_foreign_key_list('lorries')";
        var references = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(Ct);
        while (await reader.ReadAsync(Ct))
        {
            references.Add(reader.GetString(0));
        }

        return references;
    }
}
