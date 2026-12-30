using Microsoft.EntityFrameworkCore;
using Rask.Data.Tests.Shapes;
using Links = Rask.Providers.E2E.Tests.Links;
using Rows = Rask.Providers.E2E.Tests.LinkRows;

namespace Rask.Providers.E2E.Tests;

/// <summary>
///     An app that kept its links in a class of their own moves them to a <c>BelongsToMany</c> with no migration: rows with an id of
///     their own kept as text and an index with the app's sentence, and rows keyed by the two ids — each with its tenant's column.
/// </summary>
/// <remarks>Proved without a server — a model needs a provider but no connection.</remarks>
public sealed class LinkMappingDiffTests
{
    [Fact]
    public void On_sql_server_links_with_a_class_and_without_one_are_the_same_schema() =>
        AreTheSame(static o => o.UseSqlServer("Server=(local);Database=rask_model_only;Trusted_Connection=True"));

    [Fact]
    public void On_postgresql_links_with_a_class_and_without_one_are_the_same_schema() =>
        AreTheSame(static o => o.UseNpgsql("Host=localhost;Database=rask_model_only"));

    [Fact]
    public void On_sqlite_links_with_a_class_and_without_one_are_the_same_schema() =>
        AreTheSame(static o => o.UseSqlite("Data Source=:memory:"));

    private static void AreTheSame(Action<DbContextOptionsBuilder> provider)
    {
        var (before, after) = (new DbContextOptionsBuilder<Rows.LinkRowContext>(), new DbContextOptionsBuilder<Links.LinkContext>());
        provider(before);
        provider(after);
        using var rows = new Rows.LinkRowContext(before.Options);
        using var links = new Links.LinkContext(after.Options);

        var (forward, back) = ValueObjectMappingDiff.Between(rows, links);

        Assert.Equal(Statements(rows), Statements(links));
        Assert.Empty(forward);
        Assert.Empty(back);
    }

    private static IEnumerable<string> Statements(DbContext context) =>
        context.Database.GenerateCreateScript().Split("\n", StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal);
}
