namespace Rask.Cli.Commands;

/// <summary>What the release's checkout brings to rehearse: its migrations, the app's checks, the query's SQL.</summary>
internal sealed record RehearsalRelease(IReadOnlyList<RehearsalMigration> Migrations, IReadOnlyList<RehearsalCheck> Checks, string QuerySql);
