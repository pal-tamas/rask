namespace Rask.Cli.Scaffolding;

/// <summary>
/// <c>.rask/deploy.json</c>'s <c>"rehearsal"</c>: how <c>rask db rehearse</c> rehearses this app's migrations on a fresh copy
/// of production (docs/cli.md#rask-db-rehearse). Every field is optional; the defaults follow the database-server layout
/// of docs/database-backups.md (<c>/srv/mssql/&lt;name&gt;</c>, the <c>mssql-&lt;name&gt;</c> container).
/// </summary>
internal sealed class RehearsalSettings
{
    /// <summary>Production's database (default: the app's name, <c>-</c> as <c>_</c>).</summary>
    public string? Database { get; set; }

    /// <summary>The database server's container (default <c>mssql-&lt;name&gt;</c>).</summary>
    public string? Server { get; set; }

    /// <summary>The server's directory on the box: <c>sa.env</c>, <c>connection-string</c>, <c>backup/</c> (default <c>/srv/mssql/&lt;name&gt;</c>).</summary>
    public string? Home { get; set; }

    /// <summary>The directory of the migrations, from the repository's root (default: every <c>*.Designer.cs</c> found).</summary>
    public string? Migrations { get; set; }

    /// <summary>What the copy's container is started with beside its connection string: no pump, no outside service, the zone.</summary>
    public IReadOnlyDictionary<string, string>? Env { get; set; }

    /// <summary>The setting the app signs its tokens with (<c>Jwt__Key</c>): the copy gets the run's own key under it.</summary>
    public string? SigningKeyEnv { get; set; }

    /// <summary>The copy's container memory limit (default <c>3g</c>).</summary>
    public string? Memory { get; set; }

    /// <summary>The copy's container CPUs (default 4).</summary>
    public int? Cpus { get; set; }

    /// <summary>Tables the running host writes besides Rask's own, whose counts may move (<c>dbo.LoginSession</c>).</summary>
    public IReadOnlyList<string>? Moving { get; set; }

    /// <summary>Outbox handlers (SQL <c>LIKE</c> patterns) whose messages the data steps enqueue and verify waits for.</summary>
    public IReadOnlyList<string>? AwaitOutbox { get; set; }

    /// <summary>The row whose moment no migration may move, and which may not be ahead of the clock.</summary>
    public RehearsalNewest? Newest { get; set; }

    /// <summary>The real API call made through the app once it migrated the copy.</summary>
    public RehearsalQuery? Query { get; set; }
}

