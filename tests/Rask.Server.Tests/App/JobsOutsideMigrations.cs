using Microsoft.EntityFrameworkCore;
using Rask.Background;

namespace Rask.Server.Tests.App;

/// <summary>
///     The jobs tables in a hand-written test context whose migrations predate them: in its model, as every RaskApp's must be
///     now that Jobs is always on, and out of its migrations, which these tests pin as they are.
/// </summary>
internal static class JobsOutsideMigrations
{
    internal static ModelBuilder AddRaskJobsOutsideMigrations(this ModelBuilder modelBuilder)
    {
        modelBuilder.AddRaskJobs();
        modelBuilder.Entity<Job>().ToTable(t => t.ExcludeFromMigrations());
        modelBuilder.Entity<RecurringJobState>().ToTable(t => t.ExcludeFromMigrations());
        return modelBuilder;
    }
}
