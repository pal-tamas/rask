namespace Rask.Cli.Commands;

/// <summary>The database server a release's migrations are for, as its own <c>*.Designer.cs</c> files say.</summary>
internal enum RehearsalProvider
{
    /// <summary>SQL Server: <c>rehearse.sh</c>, a <c>COPY_ONLY</c> backup restored as the copy.</summary>
    SqlServer,

    /// <summary>PostgreSQL: <c>rehearse-postgres.sh</c>, a fresh <c>pg_dump</c> restored as the copy.</summary>
    Postgres,
}
