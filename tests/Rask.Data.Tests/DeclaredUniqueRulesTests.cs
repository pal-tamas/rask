using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Rask.Cqrs;

namespace Rask.Data.Tests;

/// <summary>Only something to declare filtered indexes on: which of them can be asked as a query.</summary>
public sealed class Berth
{
    public int Id { get; set; }

    public string Code { get; set; } = "";

    public int? TenantId { get; set; }

    public string Pier { get; set; } = "";

    public bool Active { get; set; }

    public string Label { get; set; } = "";
}

public sealed class BerthContext(DbContextOptions<BerthContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<Berth>(b =>
        {
            b.HasIndex(x => new { x.Code, x.TenantId }).IsUnique().HasAnnotation(UniqueViolation.MessageAnnotation, "code").HasFilter("([TenantId] IS NOT NULL)");
            b.HasIndex(x => x.Pier).IsUnique().HasAnnotation(UniqueViolation.MessageAnnotation, "pier").HasFilter("[Active] = 1");
            b.HasIndex(x => x.Label).IsUnique();
        });
}

/// <summary>
/// A declared unique rule is asked as a QUERY only by a form's dry run (DeclaredUniqueRules), never by a save: the
/// database's index decides, even on a schema Rask does not own.
/// </summary>
/// <remarks>
/// Every test here runs against tables whose unique indexes have been DROPPED, so a duplicate the save lets through
/// shows that nothing asked the rule first.
/// </remarks>
public sealed class DeclaredUniqueRulesTests : IAsyncLifetime
{
    private const int Acme = 7;
    private const int Globex = 8;

    private readonly InMemorySqlite _sqlite = new();
    private ServiceProvider _app;

    // The model surface pointed at this class's app for the test's flow alone (Db.Use): a constructor runs in the flow
    // its test does, which InitializeAsync, being async, does not hand on.
    private readonly IDisposable _db;

    public DeclaredUniqueRulesTests()
    {
        var connection = _sqlite.ConnectionString;
        var services = new ServiceCollection();
        services.AddRaskCqrs();
        services.AddRaskData<DomainContext>();
        services.AddDeclaredRuleChecks();
        services.AddDbContextFactory<DomainContext>((sp, o) => o
            .UseSqlite(connection)
            .AddInterceptors(sp.GetServices<ISaveChangesInterceptor>()));
        services.AddDbContextFactory<RaskReadDbContext>(o => o.UseSqlite(connection));

        _app = services.BuildServiceProvider(validateScopes: true);
        _db = Db.Use(_app);
    }

    public async ValueTask InitializeAsync()
    {
        // The tables, and then no unique index on any of them: the shape of a database somebody else made,
        // where what the model declares was never created.
        await using var context = await OpenAsync();
        await context.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
        var indexes = await context.Database
            .SqlQuery<string>($"SELECT name AS Value FROM sqlite_master WHERE type = 'index' AND tbl_name = 'lanes' AND sql IS NOT NULL")
            .ToListAsync(TestContext.Current.CancellationToken);
        foreach (var index in indexes)
        {
#pragma warning disable EF1002 // an identifier read back from the catalogue, not a value
            await context.Database.ExecuteSqlRawAsync($"DROP INDEX \"{index}\"", TestContext.Current.CancellationToken);
#pragma warning restore EF1002
        }
    }

    public async ValueTask DisposeAsync()
    {
        _db.Dispose();
        await _app.DisposeAsync();
        _sqlite.Dispose();
    }

    [Fact]
    public async Task A_save_asks_no_rule_first_so_a_duplicate_goes_through_where_the_index_is_not_there()
    {
        await SaveAsync(Acme, Lane.Between("Budapest", "Vienna"));

        // The database decides: with its index dropped, nothing refuses — a save never seeks a unique rule first.
        await SaveAsync(Acme, Lane.Between("Gyor", "Graz").With(name: "Budapest–Vienna"));

        Assert.Equal(2, await RowsAsync());
    }

    [Fact]
    public async Task Another_tenant_can_hold_the_same_value_because_the_index_names_the_tenant()
    {
        await SaveAsync(Acme, Lane.Between("Budapest", "Vienna"));

        await SaveAsync(Globex, Lane.Between("Budapest", "Vienna"));

        Assert.Equal(2, await RowsAsync());
    }

    [Fact]
    public async Task A_row_does_not_collide_with_itself_when_it_is_saved_again()
    {
        var id = await SaveAsync(Acme, Lane.Between("Budapest", "Vienna"));

        using (TenantInFlight.Use(Acme))
        {
            await Lane.Update(id, l => l.With(name: "Budapest–Vienna", slug: "renamed"), cancellationToken: TestContext.Current.CancellationToken);
            await Lane.Update(id, l => l.With(name: "Pest–Vienna"), cancellationToken: TestContext.Current.CancellationToken);
        }

        Assert.Equal(1, await RowsAsync());
    }

    [Fact]
    public async Task A_transaction_the_caller_opened_is_used_and_left_for_the_caller_to_end()
    {
        await using var context = await OpenAsync();
        await using var transaction = await context.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);

        using (TenantInFlight.Use(Acme))
        {
            context.Add(Lane.Between("Budapest", "Vienna"));
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        Assert.Same(transaction, context.Database.CurrentTransaction);
        await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        Assert.Equal(0, await RowsAsync());
    }

    [Fact]
    public async Task A_unique_index_with_no_message_is_not_checked_so_its_duplicate_goes_through_here()
    {
        await SaveAsync(Acme, Lane.Between("Budapest", "Vienna"));

        // Slug is IsUnique() with no message: there is no failure to raise, so nothing asks. Where the index
        // exists the database refuses; here it was dropped.
        await SaveAsync(Acme, Lane.Between("Gyor", "Graz").With(slug: "budapest-vienna"));

        Assert.Equal(2, await RowsAsync());
    }

    [Fact]
    public async Task A_null_in_one_of_the_rules_columns_is_not_checked()
    {
        await SaveAsync(Acme, Lane.Between("Budapest", "Vienna"));
        await using var context = await OpenAsync();
        var lane = context.Model.FindEntityType(typeof(Lane))!;

        IReadOnlyList<Rask.Wire.FieldFailure> failures;
        using (TenantInFlight.Across())
        {
            failures = await DeclaredUniqueRules.CheckAsync(
                context,
                lane,
                name => name switch { "Name" => "Budapest–Vienna", "TenantId" => null, "Code" => "X", "Origin" => "X", "Target" => "X", _ => null },
                selfKey: null,
                TestContext.Current.CancellationToken);
        }

        Assert.Empty(failures);
    }

    [Fact]
    public void A_filter_that_only_rules_out_its_own_nulls_counts_as_none_and_any_other_filter_skips_the_rule()
    {
        using var context = new BerthContext(OptionsLayout.LikeAddDbContext<BerthContext>().UseSqlite("Data Source=:memory:").Options);
        var berth = context.Model.FindEntityType(typeof(Berth))!;

        var asked = DeclaredUniqueRules.Rules(berth).Select(ColumnsOf).ToList();

        Assert.Equal(["Code,TenantId"], asked);
    }

    private static string ColumnsOf(IIndex index) => string.Join(',', index.Properties.Select(p => p.Name));

    private static async Task<int> SaveAsync(int tenant, Lane lane)
    {
        using (TenantInFlight.Use(tenant))
        {
            await lane.Save(cancellationToken: TestContext.Current.CancellationToken);
            return lane.Id;
        }
    }

    private async Task<int> RowsAsync()
    {
        await using var context = await OpenAsync();
        return (await context.Database.SqlQuery<int>($"SELECT COUNT(*) AS Value FROM lanes")
            .ToListAsync(TestContext.Current.CancellationToken)).Single();
    }

    private Task<DomainContext> OpenAsync() =>
        _app.GetRequiredService<IDbContextFactory<DomainContext>>().CreateDbContextAsync(TestContext.Current.CancellationToken);
}
