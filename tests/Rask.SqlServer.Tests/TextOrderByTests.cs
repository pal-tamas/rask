using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Rask.Data;

namespace Rask.SqlServer.Tests;

public sealed class Speaker
{
    public int Id { get; set; }

    public string Name { get; set; } = "";

    public string? Nickname { get; set; }

    public int Age { get; set; }

    public string BadgeId { get; set; } = "";
}

public sealed class SpeakerBadge
{
    public string Id { get; set; } = "";

    public string Label { get; set; } = "";
}

/// <summary>Speakers and the badges they wear, by a text key: nothing in it says how text compares.</summary>
public sealed class SpeakerContext(DbContextOptions<SpeakerContext> options) : DbContext(options)
{
    public DbSet<Speaker> Speakers => Set<Speaker>();

    public DbSet<SpeakerBadge> Badges => Set<SpeakerBadge>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Speaker>().HasOne<SpeakerBadge>().WithMany().HasForeignKey(s => s.BadgeId);
        modelBuilder.Entity<Speaker>().Property(s => s.Nickname).UseCollation("Latin1_General_100_BIN2");
    }
}

/// <summary>
/// The app's language orders every text <c>ORDER BY</c> on SQL Server: its collation is written into the query, the
/// columns of a database made before stay as they are, and a database collated in the language already gets none.
/// </summary>
public sealed class TextOrderByTests
{
    private const string App = "Server=db;Database=app;User Id=sa;Password=x;TrustServerCertificate=true";

    [Fact]
    public void A_bare_order_by_text_is_written_in_the_app_s_language()
    {
        using var context = Context("hu");

        var sql = context.Speakers.Where(s => s.Name == "Kovács").OrderBy(s => s.Name).ToQueryString();

        Assert.Contains("ORDER BY [s].[Name] COLLATE Hungarian_100_CI_AS_SC", sql, StringComparison.Ordinal);
        Assert.Contains("WHERE [s].[Name] = N'Kovács'", sql, StringComparison.Ordinal);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(sql, "COLLATE"));
    }

    [Fact]
    public void A_descending_order_and_a_second_key_are_each_in_the_language()
    {
        using var context = Context("hu");

        var sql = context.Speakers.OrderByDescending(s => s.Name).ThenBy(s => s.Age).ThenBy(s => s.Name + "!").ToQueryString();

        Assert.Contains("[s].[Name] COLLATE Hungarian_100_CI_AS_SC DESC", sql, StringComparison.Ordinal);
        Assert.Contains("[s].[Age]", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("[s].[Age] COLLATE", sql, StringComparison.Ordinal);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(sql, "COLLATE").Count);
    }

    [Fact]
    public void No_column_is_given_a_collation_so_a_database_made_before_is_not_migrated()
    {
        using var context = Context("hu");

        var model = context.GetService<IDesignTimeModel>().Model;

        var texts = model.GetEntityTypes().SelectMany(e => e.GetProperties())
            .Where(p => p.ClrType == typeof(string) && p.Name != nameof(Speaker.Nickname));
        Assert.All(texts, p => Assert.Null(p.GetCollation()));
    }

    [Fact]
    public void A_text_key_a_foreign_key_and_a_column_of_its_own_collation_order_as_they_are()
    {
        using var context = Context("hu");

        var keys = context.Badges.OrderBy(b => b.Id).ToQueryString();
        var foreign = context.Speakers.OrderBy(s => s.BadgeId).ToQueryString();
        var own = context.Speakers.OrderBy(s => s.Nickname).ToQueryString();

        Assert.DoesNotContain("COLLATE", keys, StringComparison.Ordinal);
        Assert.DoesNotContain("COLLATE", foreign, StringComparison.Ordinal);
        Assert.DoesNotContain("COLLATE", own, StringComparison.Ordinal);
    }

    [Fact]
    public void A_database_collated_in_the_language_already_gets_no_collate()
    {
        using var context = Context("hu", new FakeLevelReader(_ => 160, "Hungarian_100_CI_AS"));

        var sql = context.Speakers.OrderBy(s => s.Name).ToQueryString();

        Assert.DoesNotContain("COLLATE", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void A_database_collated_otherwise_gets_the_language_s_collate()
    {
        using var context = Context("hu", new FakeLevelReader(_ => 160, "SQL_Latin1_General_CP1_CI_AS"));

        var sql = context.Speakers.OrderBy(s => s.Name).ToQueryString();

        Assert.Contains("ORDER BY [s].[Name] COLLATE Hungarian_100_CI_AS_SC", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void An_app_that_names_no_language_orders_in_English()
    {
        using var context = Context(culture: null);

        var sql = context.Speakers.OrderBy(s => s.Name).ToQueryString();

        Assert.Contains("ORDER BY [s].[Name] COLLATE Latin1_General_100_CI_AS_SC", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void A_distinct_list_ordered_afterwards_is_ordered_in_the_language()
    {
        using var context = Context("hu");

        var sql = context.Speakers.Select(s => s.Name).Distinct().OrderBy(n => n).ToQueryString();

        Assert.Contains("DISTINCT", sql, StringComparison.Ordinal);
        Assert.Contains("COLLATE Hungarian_100_CI_AS_SC", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_obsolete_InTextOrder_is_written_with_the_language_s_collation_once()
    {
        using var context = Context("hu");

#pragma warning disable RASK200 // What an app that has not taken it out yet still gets.
        var sql = context.Speakers.OrderBy(s => s.Name.InTextOrder()).ToQueryString();
#pragma warning restore RASK200

        Assert.Contains("ORDER BY [s].[Name] COLLATE Hungarian_100_CI_AS_SC", sql, StringComparison.Ordinal);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(sql, "COLLATE"));
    }

    [Fact]
    public void A_database_Rask_creates_is_created_in_the_language_s_collation()
    {
        using var context = Context("hu");
        var generator = context.GetService<IMigrationsSqlGenerator>();

        var sql = string.Join("\n", generator.Generate([new SqlServerCreateDatabaseOperation { Name = "app" }]).Select(c => c.CommandText));

        Assert.Contains("COLLATE Hungarian_100_CI_AS_SC", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void A_language_SQL_Server_has_no_collation_of_is_refused_as_the_context_is_configured()
    {
        var culture = "ja";

        var refused = Assert.Throws<InvalidOperationException>(() => Context(culture));

        Assert.Contains("\"ja\"", refused.Message, StringComparison.Ordinal);
    }

    private static SpeakerContext Context(string? culture, FakeLevelReader? server = null)
    {
        var levels = new SqlServerCompatibilityLevels(
            server ?? new FakeLevelReader(_ => throw new TimeoutException("No server in a unit test.")), TimeProvider.System);
        var services = ConfigurationServices.With(new() { ["Rask:ConnectionStrings:App"] = App }, levels, culture: culture);
        return new SpeakerContext(new DbContextOptionsBuilder<SpeakerContext>().UseRaskSqlServer(services).Options);
    }
}
