using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data;

/// <summary>How a <see cref="TestDatabase" /> brings its schema up before the test runs.</summary>
internal static class SchemaStep
{
    // The schema's seed (UseSeeding / UseAsyncSeeding) runs inside it: setup, not a write of the domain.
    private const string Seeding = "The schema's seed is no write of the domain";

    /// <summary>Creates the schema straight from the model — the database a model-only test needs.</summary>
    public static async Task Create(DbContext context, CancellationToken cancellationToken)
    {
        using var seed = AcrossAggregates.Allow(Seeding);
        await context.Database.EnsureCreatedAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     Applies the app's migrations when it has any — the schema production runs on — and otherwise creates it from
    ///     the model. On a standing database that is already current, neither changes anything.
    /// </summary>
    [RequiresUnreferencedCode(DataTrimming.EfCoreUnreferencedCode)]
    public static async Task Migrate(DbContext context, CancellationToken cancellationToken)
    {
        using var seed = AcrossAggregates.Allow(Seeding);
        await (context.Database.GetMigrations().Any()
            ? context.Database.MigrateAsync(cancellationToken)
            : context.Database.EnsureCreatedAsync(cancellationToken)).ConfigureAwait(false);
    }
}
