namespace Rask.SqlServer.Tests;

/// <summary>
/// A server that answers with <paramref name="read"/> and a database collated by <paramref name="collation"/>, counting
/// how often it is asked.
/// </summary>
internal sealed class FakeLevelReader(Func<string, int?> read, string? collation = null) : ISqlServerLevelReader
{
    private int _reads;

    /// <summary>How many times the server was asked.</summary>
    public int Reads => Volatile.Read(ref _reads);

    public SqlServerDatabaseReading Read(string connectionString)
    {
        Interlocked.Increment(ref _reads);
        return new SqlServerDatabaseReading(read(connectionString), collation);
    }
}
