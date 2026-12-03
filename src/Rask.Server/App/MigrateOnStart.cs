using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Rask.Data;
using Rask.Server;

namespace Rask;

/// <summary>
/// Applies the app's pending migrations when the host starts, before anything that needs the tables runs.
/// </summary>
/// <remarks>
/// <para>
/// In <see cref="StartingAsync"/>, which the host runs for every lifecycle service before it calls ANY hosted
/// service's <c>StartAsync</c> — so it is ahead of the jobs, outbox and mail workers and of the web server itself,
/// whatever order they were registered in. Until it is done nothing is listening, so <c>/health</c> cannot answer
/// Healthy over an un-migrated database. At start rather than at <c>Build</c>, so a test that builds the app and
/// never starts it touches no database.
/// </para>
/// <para>
/// Two instances starting together are EF Core's to settle: <c>Migrate</c> takes its migration lock on every provider.
/// A hand-wired host gets this service from <c>AddRaskData&lt;TContext&gt;(…).OwnsSchema(…)</c>, whose
/// <see cref="SchemaOwnership"/> can take over a schema that predates the migrations (see <see cref="SchemaTakeover"/>)
/// and give each migration command a longer timeout.
/// </para>
/// </remarks>
internal sealed class MigrateOnStart<TContext>(
    IDbContextFactory<TContext> contexts,
    ILoggerFactory loggers,
    OwnedSchema<TContext>? owned = null,
    IDataProtectionProvider? keys = null)
    : IHostedLifecycleService, IAppMigration
    where TContext : DbContext
{
    private readonly ILogger _log = loggers.CreateLogger("Rask.Migrations");

    public Task StartingAsync(CancellationToken cancellationToken) => MigrateAsync(cancellationToken);

    public async Task MigrateAsync(CancellationToken cancellationToken)
    {
        var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            if (!db.Database.IsRelational())
            {
                return;
            }

            var context = typeof(TContext).Name;

            // A warning, not a failure: an app whose schema comes from somewhere else (EnsureCreated in a prototype,
            // a test host) still starts. And never EnsureCreated here — a schema no migration made cannot be evolved
            // by the first one that comes along.
            if (!db.Database.GetMigrations().Any())
            {
                MigrateOnStartLog.NoMigrations(_log, context);
                return;
            }

            // What EF 9+ would throw from Migrate as PendingModelChangesWarning, said with the fix. Never suppressed:
            // a model change that silently never reaches the database is the bug this exists to prevent.
            if (db.Database.HasPendingModelChanges())
            {
                throw new InvalidOperationException(
                    $"The {context} model has changed since its last migration, so the database cannot be brought up "
                    + "to date. Add a migration for the change with `rask db add <Name>` and start the app again — it "
                    + "applies the new migration itself.");
            }

            if (owned is not null)
            {
                await owned.Prepare(db, _log, cancellationToken).ConfigureAwait(false);
            }

            var pending = (await db.Database.GetPendingMigrationsAsync(cancellationToken).ConfigureAwait(false)).ToList();
            if (pending.Count > 0)
            {
                var names = string.Join(", ", pending);
                MigrateOnStartLog.Applying(_log, pending.Count, names);

                await ApplyAsync(db, names, cancellationToken).ConfigureAwait(false);
            }

            // With nothing pending too: a migration `dotnet ef` applied ran none of its C#.
            await RunDataStepsAsync(db, cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<IReadOnlyList<PendingMigration>> PendingAsync(CancellationToken cancellationToken)
    {
        var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            if (!db.Database.IsRelational())
            {
                return [];
            }

            var migrations = db.GetService<IMigrationsAssembly>();
            var provider = db.Database.ProviderName ?? "";
            var pending = await db.Database.GetPendingMigrationsAsync(cancellationToken).ConfigureAwait(false);
            return
            [
                .. pending.Select(id => new PendingMigration(
                    id,
                    migrations.Migrations.TryGetValue(id, out var type) &&
                    ExclusiveMigrations.IsExclusive(migrations.CreateMigration(type, provider)))),
            ];
        }
    }

    private async Task RunDataStepsAsync(TContext db, CancellationToken cancellationToken)
    {
        // A step that moves a Secret column (Secrets.Encrypt) runs before the hosted services start, and so before
        // SecretsAtStart hands the key ring on: it is handed on here.
        SecretKeeping.Default ??= keys;
        try
        {
            foreach (var migration in await DataSteps.RunPendingAsync(db, cancellationToken).ConfigureAwait(false))
            {
                MigrateOnStartLog.RanDataSteps(_log, migration);
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            throw new InvalidOperationException(
                $"A data step of a migration failed, so the app did not start: {e.Message} The schema is migrated; the step "
                + "runs again on the next start (or `rask db migrate`), so fix its cause and start again.",
                e);
        }
    }

    private async Task ApplyAsync(TContext db, string names, CancellationToken cancellationToken)
    {
        try
        {
            var session = await MigrationSession.Open(db, cancellationToken).ConfigureAwait(false);
            await using (session.ConfigureAwait(false))
            {
                await db.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            throw new InvalidOperationException(
                $"Applying {names} to the database failed, so the app did not start: {e.Message} Fix the cause "
                + "and start again. If a release step applies migrations instead, turn this off "
                + (owned?.TurnOff ?? RaskDatabase.MigrateOnStartOff),
                e);
        }
    }

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
