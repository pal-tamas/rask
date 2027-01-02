using Microsoft.EntityFrameworkCore;
using Rask.Data.Tests.Shapes;
using Links = Rask.Providers.E2E.Tests.Links;
using Rows = Rask.Providers.E2E.Tests.LinkRows;

namespace Rask.Providers.E2E.Tests;

/// <summary>
///     An app that kept its links in a class of their own moves them to a <c>BelongsToMany</c> with no migration: rows with an id of
///     their own, a uuid kept as text or a number of the database's, an index with the app's sentence, and rows keyed by the two
///     ids — each with its tenant's column.
/// </summary>
/// <remarks>Proved without a server — a model needs a provider but no connection.</remarks>
public sealed class LinkMappingDiffTests
{
    [Fact]
    public void On_sql_server_links_with_a_class_and_without_one_are_the_same_schema() =>
        Assert.Empty(AreTheSame(ProviderLeg.Shaped<Rows.LinkRowContext>(SqlServer, static o => new(o)), ProviderLeg.Shaped<Links.LinkContext>(SqlServer, static o => new(o))));

    [Fact]
    public void On_postgresql_links_with_a_class_and_without_one_are_the_same_schema() =>
        Assert.Empty(AreTheSame(ProviderLeg.Shaped<Rows.LinkRowContext>(Postgres, static o => new(o)), ProviderLeg.Shaped<Links.LinkContext>(Postgres, static o => new(o))));

    // The way back to a class makes a Guid of a row's id again, which may be any text: one rewrite, of the ids into lower case.
    [Fact]
    public void On_sqlite_links_with_a_class_and_without_one_are_the_same_schema() =>
        Assert.Equal(["SqlOperation"], AreTheSame(ProviderLeg.Shaped<Rows.LinkRowContext>(Sqlite, static o => new(o)), ProviderLeg.Shaped<Links.LinkContext>(Sqlite, static o => new(o))));

    // `OnDelete("…")` on the list of a mast says the sentence alone: the key keeps what the app says once for them all.
    [Fact]
    public void On_sql_server_keys_that_say_restrict_stay_so_under_a_sentence_of_the_lists_own() =>
        Assert.Empty(AreTheSame(ProviderLeg.Shaped<Rows.RestrictedLinkRowContext>(SqlServer, static o => new(o)), ProviderLeg.Shaped<Links.RestrictedLinkContext>(SqlServer, static o => new(o))));

    [Fact]
    public void On_postgresql_keys_that_say_restrict_stay_so_under_a_sentence_of_the_lists_own() =>
        Assert.Empty(AreTheSame(ProviderLeg.Shaped<Rows.RestrictedLinkRowContext>(Postgres, static o => new(o)), ProviderLeg.Shaped<Links.RestrictedLinkContext>(Postgres, static o => new(o)), "ON DELETE RESTRICT"));

    [Fact]
    public void On_sqlite_keys_that_say_restrict_stay_so_under_a_sentence_of_the_lists_own() =>
        Assert.Equal(["SqlOperation"], AreTheSame(ProviderLeg.Shaped<Rows.RestrictedLinkRowContext>(Sqlite, static o => new(o)), ProviderLeg.Shaped<Links.RestrictedLinkContext>(Sqlite, static o => new(o)), "ON DELETE RESTRICT"));

    // The options every suite of a provider has: a shape of its own would be one more of the twenty a process may hold.
    private static DbContextOptionsBuilder<T> SqlServer<T>(DbContextOptionsBuilder<T> o)
        where T : DbContext => o.UseRaskSqlServerAt("Server=(local);Database=rask_model_only;Trusted_Connection=True");

    private static DbContextOptionsBuilder<T> Postgres<T>(DbContextOptionsBuilder<T> o)
        where T : DbContext => o.UseRaskPostgresAt("Host=localhost;Database=rask_model_only");

    private static DbContextOptionsBuilder<T> Sqlite<T>(DbContextOptionsBuilder<T> o)
        where T : DbContext => o.UseRaskSqliteAt("Data Source=:memory:");

    // What the way back would migrate, the way there being nothing.
    private static IReadOnlyList<string> AreTheSame(DbContext rows, DbContext links, string? saying = null)
    {
        using var before = rows;
        using var after = links;

        var (forward, back) = ValueObjectMappingDiff.Between(rows, links);

        Assert.Equal(Statements(rows), Statements(links));
        Assert.True(saying is null || links.Database.GenerateCreateScript().Contains(saying, StringComparison.Ordinal));
        Assert.Empty(forward);
        return back;
    }

    private static IEnumerable<string> Statements(DbContext context) =>
        context.Database.GenerateCreateScript().Split("\n", StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal);
}
