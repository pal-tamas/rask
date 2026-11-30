using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Rask.Data;

namespace Rask.Postgres.Tests;

public sealed class Payee
{
    public int Id { get; set; }

    public string Name { get; set; } = "";
}

/// <summary>A model of an app whose language is Hungarian: nothing in it says how text compares.</summary>
public sealed class HungarianPayees(DbContextOptions<HungarianPayees> options) : DbContext(options)
{
    public DbSet<Payee> Payees => Set<Payee>();
}

public sealed class Ledger
{
    public string Code { get; set; } = "";

    public string Title { get; set; } = "";
}

public sealed class Posting
{
    public int Id { get; set; }

    public string LedgerCode { get; set; } = "";

    public string Memo { get; set; } = "";
}

/// <summary>Text keys: a ledger keyed by its code, and postings that reference it by that code.</summary>
public sealed class HungarianLedgers(DbContextOptions<HungarianLedgers> options) : DbContext(options)
{
    public DbSet<Ledger> Ledgers => Set<Ledger>();

    public DbSet<Posting> Postings => Set<Posting>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Ledger>().HasKey(l => l.Code);
        modelBuilder.Entity<Posting>().HasOne<Ledger>().WithMany().HasForeignKey(p => p.LedgerCode);
    }
}

// The app's language on PostgreSQL: through UseRaskPostgres a nondeterministic ICU collation its migrations create,
// keys binary; a plain UseNpgsql changes no column.
public sealed class TextOrderTests
{
    internal static readonly IServiceProvider Services = ServicesIn("hu");

    [Fact]
    public void Through_UseRaskPostgres_every_text_column_is_created_with_the_case_insensitive_collation()
    {
        using var context = new HungarianPayees(new DbContextOptionsBuilder<HungarianPayees>().UseRaskPostgres(Services).Options);

        var script = context.Database.GenerateCreateScript();

        Assert.Contains("CREATE COLLATION IF NOT EXISTS rask_text (PROVIDER = icu, LOCALE = 'hu-u-ks-level2', DETERMINISTIC = false);", script, StringComparison.Ordinal);
        Assert.Contains("server_version_num", script, StringComparison.Ordinal);
        Assert.Contains("\"Name\" text COLLATE rask_text NOT NULL", script, StringComparison.Ordinal);
        Assert.True(
            script.IndexOf("CREATE COLLATION", StringComparison.Ordinal) < script.IndexOf("CREATE TABLE", StringComparison.Ordinal));
    }

    [Fact]
    public void Through_UseRaskPostgres_a_text_key_and_the_foreign_key_to_it_are_binary_collated()
    {
        using var context = new HungarianLedgers(new DbContextOptionsBuilder<HungarianLedgers>().UseRaskPostgres(Services).Options);

        var script = context.Database.GenerateCreateScript();

        Assert.Contains("\"Code\" text COLLATE \"C\" NOT NULL", script, StringComparison.Ordinal);
        Assert.Contains("\"LedgerCode\" text COLLATE \"C\" NOT NULL", script, StringComparison.Ordinal);
        Assert.Contains("\"Title\" text COLLATE rask_text NOT NULL", script, StringComparison.Ordinal);
        Assert.Contains("\"Memo\" text COLLATE rask_text NOT NULL", script, StringComparison.Ordinal);
    }

    [Fact]
    public void Through_UseRaskPostgres_a_bare_order_by_is_the_column_s_own_collation()
    {
        using var context = new HungarianPayees(new DbContextOptionsBuilder<HungarianPayees>().UseRaskPostgres(Services).Options);

        var sql = context.Payees.OrderBy(p => p.Name).ToQueryString();

        Assert.Contains("ORDER BY p.\"Name\"", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("COLLATE", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void Through_UseRaskPostgres_the_obsolete_InTextOrder_is_ordered_by_that_collation()
    {
        using var context = new HungarianPayees(new DbContextOptionsBuilder<HungarianPayees>().UseRaskPostgres(Services).Options);

#pragma warning disable RASK200 // What an app that has not taken it out yet still gets.
        var sql = context.Payees.OrderBy(p => p.Name.InTextOrder()).ToQueryString();
#pragma warning restore RASK200

        Assert.Contains("ORDER BY p.\"Name\" COLLATE rask_text", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void An_app_that_names_no_language_compares_in_English()
    {
        using var context = new HungarianPayees(new DbContextOptionsBuilder<HungarianPayees>().UseRaskPostgres(ServicesIn(culture: null)).Options);

        var script = context.Database.GenerateCreateScript();

        Assert.Contains("LOCALE = 'en-u-ks-level2'", script, StringComparison.Ordinal);
    }

    [Fact]
    public void A_database_whose_collation_is_another_language_s_stops_the_migration()
    {
        using var context = new HungarianPayees(new DbContextOptionsBuilder<HungarianPayees>().UseRaskPostgres(Services).Options);

        var script = context.Database.GenerateCreateScript();

        Assert.Contains("to_regcollation('rask_text')", script, StringComparison.Ordinal);
        Assert.Contains("split_part(colllocale, '-', 1) <> 'hu'", script, StringComparison.Ordinal);
        Assert.True(
            script.IndexOf("to_regcollation", StringComparison.Ordinal) < script.IndexOf("CREATE COLLATION IF NOT EXISTS rask_text", StringComparison.Ordinal));
    }

    [Fact]
    public void Through_a_plain_UseNpgsql_no_column_is_given_a_collation()
    {
        using var context = Plain();

        var script = context.Database.GenerateCreateScript();

        Assert.DoesNotContain("COLLATE", script, StringComparison.Ordinal);
    }

    private static HungarianPayees Plain() =>
        new(new DbContextOptionsBuilder<HungarianPayees>().UseNpgsql("Host=localhost;Database=rask").Options);

    internal static IServiceProvider ServicesIn(string? culture) =>
        new ConfigurationServices(
            new ConfigurationBuilder()
                .AddInMemoryCollection([new KeyValuePair<string, string?>("Rask:ConnectionStrings:App", "Host=localhost;Database=rask")])
                .Build(),
            culture is null ? null : new Language(culture));

    // The configuration, and the app's language: all UseRaskPostgres asks the provider for.
    private sealed class ConfigurationServices(IConfiguration configuration, IAppLanguageSource? language) : IServiceProvider
    {
        public object? GetService(Type serviceType) =>
            serviceType == typeof(IConfiguration) ? configuration
            : serviceType == typeof(IAppLanguageSource) ? language
            : null;
    }

    private sealed class Language(string culture) : IAppLanguageSource
    {
        public string AppLanguage => culture;
    }
}
