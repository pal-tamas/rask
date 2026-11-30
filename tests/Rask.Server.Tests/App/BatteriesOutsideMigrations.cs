using Microsoft.EntityFrameworkCore;
using Rask.Auth;
using Rask.Background;
using Rask.Caching;
using Rask.Mailing;
using Rask.Storage;
using Rask.WebPush;

namespace Rask.Server.Tests.App;

/// <summary>
///     The always-on batteries' tables in a hand-written test context whose migrations predate them: in its model, as
///     every RaskApp's must be now that those batteries have no switch, and out of its migrations, which these tests pin
///     as they are.
/// </summary>
internal static class BatteriesOutsideMigrations
{
    internal static ModelBuilder AddRaskBatteriesOutsideMigrations(this ModelBuilder modelBuilder)
    {
        var before = modelBuilder.Model.GetEntityTypes().Select(e => e.Name).ToHashSet(StringComparer.Ordinal);

        modelBuilder.AddRaskAuth();
        modelBuilder.AddRaskJobs();
        modelBuilder.AddRaskMail();
        modelBuilder.AddRaskCache();
        modelBuilder.AddRaskStorage();
        modelBuilder.AddRaskWebPush();

        foreach (var entity in modelBuilder.Model.GetEntityTypes().Where(e => !before.Contains(e.Name)).ToList())
        {
            entity.SetIsTableExcludedFromMigrations(true);
        }

        return modelBuilder;
    }
}
