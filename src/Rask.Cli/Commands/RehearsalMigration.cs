namespace Rask.Cli.Commands;

/// <summary>A migration of the release, as its source says: its id, the tables its data step changes the rows of, and whether it runs again.</summary>
internal sealed record RehearsalMigration(string Id, IReadOnlyList<string> Declares, bool RunsAgain);
