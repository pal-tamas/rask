namespace Rask.SqlServer;

/// <summary>What one probe of a connection string's database read: its compatibility level and its default collation.</summary>
/// <param name="Level">The level, or null when the server reports none Rask can map.</param>
/// <param name="Collation">The database's default collation, or null when the database is not there yet.</param>
internal sealed record SqlServerDatabaseReading(int? Level, string? Collation);
