using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Providers.E2E.Tests;

/// <summary>One migration as Rask scaffolds it: the model it leads to, its way up and its way down.</summary>
/// <param name="Model">The model of its snapshot.</param>
/// <param name="Up">What applying it does.</param>
/// <param name="Down">What taking it back does.</param>
/// <param name="Before">The model it starts from.</param>
internal sealed record OverlapStep(IModel Model, IReadOnlyList<MigrationOperation> Up, IReadOnlyList<MigrationOperation> Down, IModel Before)
{
    /// <summary>The SQL of its own the migration runs, one statement a line.</summary>
    public string Said => string.Join('\n', Up.OfType<SqlOperation>().Select(static o => o.Sql));
}

/// <summary>
///     The two migrations a release and the next one scaffold over the release before's snapshot, and a deploy of one: what
///     <c>rask db add</c> and <c>rask db update</c> do, run on the provider.
/// </summary>
internal static class OverlapSteps
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The expand step, over the model of the release before, and the contract step, over the expand's.</summary>
    /// <param name="before">A context of the release before.</param>
    /// <param name="expanding">A context of this release, a type no other snapshot built a model for.</param>
    /// <param name="running">A context of this release as it runs on the expand step, and scaffolds the next.</param>
    public static async Task<(OverlapStep Expand, OverlapStep Contract)> ScaffoldAsync(
        Func<DbContext> before, Func<DbContext> expanding, Func<DbContext> running)
    {
        IModel old;
        await using (var context = before())
        {
            old = context.GetService<IDesignTimeModel>().Model;
        }

        RetiredColumns.SnapshotInFlow.Value = old;
        OverlapStep expand;
        await using (var context = expanding())
        {
            expand = Step(context, old);
        }

        RetiredColumns.SnapshotInFlow.Value = expand.Model;
        await using var next = running();
        return (expand, Step(next, expand.Model));
    }

    /// <summary>Whether the model of <paramref name="open" /> has a change the snapshot lacks.</summary>
    public static async Task<bool> IsPendingAsync(Func<DbContext> open, OverlapStep step)
    {
        await using var context = open();
        return context.GetService<IMigrationsModelDiffer>().HasDifferences(step.Before.GetRelationalModel(), step.Model.GetRelationalModel());
    }

    /// <summary>Applies a step, a deploy of its own: a connection of its own, so nothing of the run before is in its session.</summary>
    public static Task ApplyAsync(Func<DbContext> open, OverlapStep step) => RunAsync(open, step.Up, step.Model);

    /// <summary>Takes a step back, in a run of its own.</summary>
    public static Task TakeBackAsync(Func<DbContext> open, OverlapStep step) => RunAsync(open, step.Down, step.Before);

    /// <summary>Runs the operations on a context's connection, as the migrator runs a migration's.</summary>
    public static async Task ExecuteAsync(DbContext context, IReadOnlyList<MigrationOperation> operations, IModel model)
    {
        var commands = context.GetService<IMigrationsSqlGenerator>().Generate(operations, model);
        await context.GetService<IMigrationCommandExecutor>().ExecuteNonQueryAsync(commands, context.GetService<IRelationalConnection>(), Ct);
    }

    private static async Task RunAsync(Func<DbContext> open, IReadOnlyList<MigrationOperation> operations, IModel model)
    {
        await using var context = open();
        await ExecuteAsync(context, operations, model);
        if (context.Database.GetDbConnection() is SqliteConnection sqlite)
        {
            // A pooled SQLite connection keeps its temporary tables: a deploy is a process of its own.
            SqliteConnection.ClearPool(sqlite);
        }
    }

    private static OverlapStep Step(DbContext context, IModel before)
    {
        var model = context.GetService<IDesignTimeModel>().Model;
        var differ = context.GetService<IMigrationsModelDiffer>();
        return new OverlapStep(
            model,
            differ.GetDifferences(before.GetRelationalModel(), model.GetRelationalModel()),
            differ.GetDifferences(model.GetRelationalModel(), before.GetRelationalModel()),
            before);
    }
}
