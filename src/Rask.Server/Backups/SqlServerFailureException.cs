namespace Rask.Backups;

/// <summary>What SQL Server refused a statement with: its error number, and every message it gave.</summary>
internal sealed class SqlServerFailureException(int number, byte severity, IReadOnlyList<string> messages, Exception? inner = null)
    : InvalidOperationException(messages.Count == 0 ? $"SQL Server error {number}." : string.Join(" ", messages), inner)
{
    /// <summary>The error number (4214: a log backup with no base yet).</summary>
    public int Number => number;

    /// <summary>The severity: under 20 the server and the connection are fine, and the statement alone failed.</summary>
    public byte Severity => severity;

    /// <summary>Each message the server gave.</summary>
    public IReadOnlyList<string> Messages => messages;
}
