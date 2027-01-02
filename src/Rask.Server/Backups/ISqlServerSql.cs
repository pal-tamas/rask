namespace Rask.Backups;

/// <summary>
/// The SQL <see cref="SqlServerBackups"/> sends, one statement at a time, each in a database it names — the seam between
/// what to say to SQL Server (<see cref="SqlServerBackups"/>, unit-tested) and saying it (<see cref="SqlServerSql"/>,
/// proved against a real server by the providers gate). A statement the server refuses throws <see cref="SqlServerFailureException"/>.
/// </summary>
internal interface ISqlServerSql
{
    /// <summary>Runs <paramref name="sql"/> in <paramref name="database"/>, with no time limit: a backup takes as long as it takes.</summary>
    Task Execute(string database, string sql, IReadOnlyList<(string Name, object? Value)> parameters, CancellationToken cancellationToken);

    /// <summary>The first column of the first row <paramref name="sql"/> answers, or null.</summary>
    Task<object?> Scalar(string database, string sql, CancellationToken cancellationToken);

    /// <summary>Every row <paramref name="sql"/> answers, its columns in order.</summary>
    Task<IReadOnlyList<object?[]>> Rows(string database, string sql, IReadOnlyList<(string Name, object? Value)> parameters, CancellationToken cancellationToken);
}
