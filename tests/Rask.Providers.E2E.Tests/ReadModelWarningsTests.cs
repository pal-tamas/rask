using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Rask.Providers.E2E.Tests;

/// <summary>
///     The model of the read faces is built with no warning, also over a context that does not hold every entity: how exact a decimal is
///     kept is the entity's to say, where it is mapped, and a face stores nothing.
/// </summary>
/// <remarks>Proved without a server — a model needs a provider but no connection.</remarks>
public sealed class ReadModelWarningsTests
{
    [Fact]
    public void On_sql_server_the_faces_of_entities_a_context_leaves_out_warn_of_nothing()
    {
        var said = new List<string>();
        using var write = Db.Use(static () => ProviderLeg.Shaped<DraftMergeDbContext>(SqlServer, static o => new(o)));
        using var read = ProviderLeg.Shaped<RaskReadDbContext>(o => SqlServer(o).LogTo(said.Add, LogLevel.Warning), static o => new(o));

        var faces = read.Model.GetEntityTypes().Count();

        Assert.True(faces > 2, "The model holds the faces of more entities than the context.");
        Assert.Empty(said);
    }

    private static DbContextOptionsBuilder<T> SqlServer<T>(DbContextOptionsBuilder<T> o)
        where T : DbContext => o.UseRaskSqlServerAt("Server=(local);Database=rask_model_only;Trusted_Connection=True");
}
