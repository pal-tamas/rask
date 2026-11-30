namespace Rask.SqlServer;

/// <summary>
/// Asks a SQL Server which compatibility level EF Core should generate SQL for, and which collation the database
/// compares text by.
/// </summary>
/// <remarks>A seam so the cache in front of it is tested without a server; the real one is <see cref="SqlServerLevelReader"/>.</remarks>
internal interface ISqlServerLevelReader
{
    /// <summary>
    /// The compatibility level and default collation of the database <paramref name="connectionString"/> names — the
    /// level null when the server reports nothing Rask can map, the collation null when the database is not there yet.
    /// Throws when the server cannot be reached.
    /// </summary>
    SqlServerDatabaseReading Read(string connectionString);
}
