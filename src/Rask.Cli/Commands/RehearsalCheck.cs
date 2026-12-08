namespace Rask.Cli.Commands;

/// <summary>One of the app's checks (<c>.rask/rehearsal/checks/&lt;name&gt;.sql</c>): what it asks, and what may become of the answer.</summary>
internal sealed record RehearsalCheck(string Name, string Sql, string Rule);
