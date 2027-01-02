using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;
using Rask.Data;

namespace Rask.SQLite.EntityFrameworkCore.Tests;

public readonly partial record struct CrateId(Guid Value);

internal sealed class Crate : Aggregate<CrateId>
{
    public string Label { get; private set; } = "";

    public static Crate Labelled(CrateId id, string label)
    {
        var crate = new Crate { Label = label };
        typeof(Entity<CrateId>).GetProperty(nameof(Id))!.SetValue(crate, id);   // the test's own fixed key, put in place as EF Core puts a stored one (Rask gives a new entity its own: RASK239)
        return crate;
    }
}

/// <summary>A row that names its crate by a plain <see cref="Guid" />, beside the crate's typed id.</summary>
internal sealed class Tag
{
    public Guid Id { get; set; }

    public Guid CrateKey { get; set; }

    public Guid? Previous { get; set; }

    public string Name { get; set; } = "";
}

/// <summary>A typed id and plain Guids on SQLite, as a Rask context maps them.</summary>
internal class CrateContext(DbContextOptions options) : DbContext(options)
{
    public DbSet<Crate> Crates => Set<Crate>();

    public DbSet<Tag> Tags => Set<Tag>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Crate>();
        modelBuilder.Entity<Tag>();
        modelBuilder.ApplyRaskConventions();
    }
}

/// <summary>The same tables as a release before this one wrote them, on a plain <c>UseSqlite</c>: a Guid in upper case.</summary>
internal sealed class LegacyCrateContext(DbContextOptions options) : CrateContext(options);

// On SQLite every Guid is one text — lower case, as .NET prints it — so a plain Guid column and a typed id's compare
// equal, a parameter and a Contains find their rows, a version-7 id sorts by time, and a database written in upper case
// is lowered once by the first migration after the change.
public sealed class SqliteGuidTextTests : IAsyncLifetime
{
    private static readonly Guid First = Guid.Parse("019ad3c1-0000-7000-8000-00000000000a");
    private static readonly Guid Second = Guid.Parse("019ad3c1-0001-7000-8000-00000000000b");
    private static readonly Guid Third = Guid.Parse("019ad3c2-0000-7000-8000-00000000000c");

    private readonly InMemorySqlite _database = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => _database.DisposeAsync();

    [Fact]
    public async Task A_plain_guid_and_a_typed_id_are_stored_as_the_same_lower_case_text_and_join()
    {
        await using var context = await CreatedAsync();
        context.Add(Crate.Labelled(new CrateId(First), "apples"));
        context.Add(new Tag { Id = Second, CrateKey = First, Name = "red" });
        await context.SaveChangesAsync(Cancellation);

        var stored = await Text(context, "SELECT {crate} || ' ' || {key} || ' ' || {tag} AS \"Value\" FROM {tags} JOIN {crates} ON {crate} = {key}");

        Assert.Equal($"{First} {First} {Second}", stored);
    }

    [Fact]
    public async Task A_guid_parameter_a_contains_and_raw_sql_find_their_rows()
    {
        await using var context = await CreatedAsync();
        context.AddRange(
            new Tag { Id = First, CrateKey = Third, Name = "first" },
            new Tag { Id = Second, CrateKey = Third, Name = "second", Previous = First });
        await context.SaveChangesAsync(Cancellation);
        List<Guid> wanted = [Second, Guid.NewGuid()];
        Guid? previous = First;

        var byParameter = await context.Tags.Where(t => t.Id == First).Select(t => t.Name).SingleAsync(Cancellation);
        var byNullable = await context.Tags.Where(t => t.Previous == previous).Select(t => t.Name).SingleAsync(Cancellation);
        var byContains = await context.Tags.Where(t => wanted.Contains(t.Id)).Select(t => t.Name).SingleAsync(Cancellation);
        var byConstant = await context.Tags.Where(t => t.Id == Guid.Parse("019ad3c1-0001-7000-8000-00000000000b")).CountAsync(Cancellation);
        var byRawSql = await context.Tags.FromSql($"SELECT * FROM tags WHERE id = {Second}").Select(t => t.Name).SingleAsync(Cancellation);

        Assert.Equal(("first", "second", "second", 1, "second"), (byParameter, byNullable, byContains, byConstant, byRawSql));
    }

    [Fact]
    public async Task Version_7_ids_sort_by_the_time_they_were_made()
    {
        await using var context = await CreatedAsync();
        context.AddRange(
            new Tag { Id = Third, Name = "third" },
            new Tag { Id = First, Name = "first" },
            new Tag { Id = Second, Name = "second" });
        await context.SaveChangesAsync(Cancellation);

        var ordered = await context.Tags.OrderBy(t => t.Id).Select(t => t.Name).ToListAsync(Cancellation);
        var newest = await context.Tags.MaxAsync(t => t.Id, Cancellation);

        Assert.Equal(["first", "second", "third"], ordered);
        Assert.Equal(Third, newest);
    }

    [Fact]
    public async Task The_first_migration_after_the_change_lowers_every_guid_an_existing_database_holds_once()
    {
        await using var legacy = new LegacyCrateContext(new DbContextOptionsBuilder<LegacyCrateContext>().UseSqlite(_database.ConnectionString).Options);
        await legacy.Database.EnsureCreatedAsync(Cancellation);
        legacy.Add(new Tag { Id = Second, CrateKey = First, Previous = Third, Name = "red" });
        await legacy.SaveChangesAsync(Cancellation);
        var written = await Text(legacy, "SELECT {tag} AS \"Value\" FROM {tags}");
        await using var today = Today();
        var before = legacy.GetService<IDesignTimeModel>().Model.GetRelationalModel();
        var after = today.GetService<IDesignTimeModel>().Model.GetRelationalModel();
        var differ = today.GetService<IMigrationsModelDiffer>();

        var operations = differ.GetDifferences(before, after);
        var commands = today.GetService<IMigrationsSqlGenerator>().Generate(operations, today.GetService<IDesignTimeModel>().Model);
        await today.GetService<IMigrationCommandExecutor>().ExecuteNonQueryAsync(commands, today.GetService<IRelationalConnection>(), Cancellation);
        var found = await today.Tags.Where(t => t.Id == Second && t.CrateKey == First && t.Previous == Third).CountAsync(Cancellation);

        Assert.Equal(Second.ToString().ToUpperInvariant(), written);
        Assert.True(differ.HasDifferences(before, after));
        Assert.True(ExclusiveMigrations.IsExclusive(new Written(operations)));
        Assert.Contains("UPDATE \"tags\" SET \"id\" = lower(\"id\") WHERE \"id\" <> lower(\"id\");", Assert.Single(operations.OfType<SqlOperation>()).Sql, StringComparison.Ordinal);
        Assert.Equal(1, found);
        Assert.Equal($"{Second} {First} {Third}", await Text(today, "SELECT {tag} || ' ' || {key} || ' ' || \"previous\" AS \"Value\" FROM {tags}"));
        Assert.False(differ.HasDifferences(after, after));
        Assert.Empty(differ.GetDifferences(null, after).OfType<SqlOperation>());
    }

    [Fact]
    public void Every_guid_column_of_a_sqlite_model_is_marked_and_no_other_one()
    {
        using var context = Today();

        var marked = context.GetService<IDesignTimeModel>().Model.GetEntityTypes()
            .SelectMany(static e => e.GetProperties())
            .Where(static p => p.FindAnnotation(GuidsInLowerCase.Annotation)?.Value is true)
            .Select(static p => p.DeclaringType.ClrType.Name + "." + p.Name)
            .Order(StringComparer.Ordinal);

        Assert.Equal(["Crate.Id", "Tag.CrateKey", "Tag.Id", "Tag.Previous"], marked);
    }

    private CrateContext Today() => new(new DbContextOptionsBuilder<CrateContext>().UseRaskSqliteAt(_database.ConnectionString).Options);

    private async Task<CrateContext> CreatedAsync()
    {
        var context = Today();
        await context.Database.EnsureCreatedAsync(Cancellation);
        return context;
    }

    // A text the SQL reads, its {placeholders} the model's own names.
    private static async Task<string> Text(CrateContext context, string sql)
    {
        var crate = context.Model.FindEntityType(typeof(Crate))!;
        var tag = context.Model.FindEntityType(typeof(Tag))!;
#pragma warning disable EF1002 // the names are the model's own, not input
        return await context.Database.SqlQueryRaw<string>(sql
                .Replace("{crates}", Quoted(crate.GetTableName()!), StringComparison.Ordinal)
                .Replace("{tags}", Quoted(tag.GetTableName()!), StringComparison.Ordinal)
                .Replace("{crate}", Quoted(crate.GetTableName()!) + "." + Quoted(crate.FindProperty(nameof(Crate.Id))!.GetColumnName()), StringComparison.Ordinal)
                .Replace("{tag}", Quoted(tag.GetTableName()!) + "." + Quoted(tag.FindProperty(nameof(Tag.Id))!.GetColumnName()), StringComparison.Ordinal)
                .Replace("{key}", Quoted(tag.FindProperty(nameof(Tag.CrateKey))!.GetColumnName()), StringComparison.Ordinal))
            .SingleAsync(Cancellation);
#pragma warning restore EF1002
    }

    private static string Quoted(string name) => "\"" + name + "\"";

    private sealed class Written(IReadOnlyList<MigrationOperation> operations) : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Operations.AddRange(operations);
    }
}
