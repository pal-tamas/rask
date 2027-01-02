namespace Rask.Cli.Scaffolding;

/// <summary>
///     Tries a release's migrations on a fresh copy of the production database, on its own server, before the release is deployed. For an
///     app on SQL Server or PostgreSQL.
/// </summary>
/// <remarks>
///     <para>
///         <c>rask db rehearse</c> restores a copy beside the production database, starts the release against it and compares the two. The
///         rehearsal fails when a migration fails, when a table's number of rows changed and nobody said it would, or when a check answers
///         differently. Production is only read, no message it had waiting is sent from the copy, and the copy is removed at the end,
///         whatever happened. No row leaves the server.
///     </para>
///     <para><b>What a migration may change</b></para>
///     <para>A migration that changes the number of rows on purpose says so in its source, one line for its tables:</para>
///     <code lang="text">
/// // Rehearsal: rows change in dbo.Order dbo.OrderLine
/// // Rehearsal: runs again
///     </code>
///     <para>
///         The second line has its data step run twice, and the second run must change nothing. On PostgreSQL a table is
///         <c>public.orders</c>.
///     </para>
///     <para><b>Your own checks</b></para>
///     <para>
///         A file in <c>.rask/rehearsal/checks/</c> is one query. What it answers must be the same before and after:
///     </para>
///     <code lang="sql">
/// -- rehearsal: same
/// SELECT Currency, SUM(Total) FROM dbo.[Order] GROUP BY Currency
///     </code>
///     <para>
///         <c>-- rehearsal: show</c> prints both answers and compares nothing.
///     </para>
///     <para><b>In a workflow</b></para>
///     <code lang="yaml">
/// - name: Rehearse the migrations on a copy of production
///   run: rask db rehearse
///     </code>
///     <para>Give the job a <c>concurrency</c> group: a server rehearses one release at a time.</para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Rehearsing with the release's real settings. Name in <c>env</c> what the copy must not do, such as reach an outside service, and
///         in <c>signingKeyEnv</c> the setting with the signing key: the copy gets a key of its own.
///     </para>
/// </remarks>
/// <example>
///     <code lang="bash">
/// rask db rehearse --pending
/// rask db rehearse
///     </code>
///     <code lang="json">
/// {
///   "host": "deploy@box.example.com",
///   "name": "shop",
///   "rehearsal": {
///     "env": { "Shop__Payments": "off" },
///     "moving": ["dbo.Visit"],
///     "newest": { "table": "dbo.Order", "column": "PlacedAt" }
///   }
/// }
///     </code>
/// </example>
/// <settings section="rehearsal" page="rehearsal" file=".rask/deploy.json" />
/// <page address="rehearsal" title="Rehearsing a migration" group="Command line" order="5" steps="none" search="Rehearse database migrations on a production copy" />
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

    /// <summary>What the copy's container is started with beside its connection string: no printer, no outside service, the zone.</summary>
    public IReadOnlyDictionary<string, string>? Env { get; set; }

    /// <summary>The setting the app signs its tokens with (<c>Jwt__Key</c>): the copy gets the run's own key under it.</summary>
    public string? SigningKeyEnv { get; set; }

    /// <summary>The copy's container memory limit (default <c>3g</c>).</summary>
    public string? Memory { get; set; }

    /// <summary>The copy's container CPUs (default 4).</summary>
    public int? Cpus { get; set; }

    /// <summary>Tables the running host writes besides Rask's own, whose counts may move (<c>dbo.Visit</c>).</summary>
    public IReadOnlyList<string>? Moving { get; set; }

    /// <summary>Outbox handlers (SQL <c>LIKE</c> patterns) whose messages the data steps enqueue and verify waits for.</summary>
    public IReadOnlyList<string>? AwaitOutbox { get; set; }

    /// <summary>The row whose moment no migration may move, and which may not be ahead of the clock.</summary>
    public RehearsalNewest? Newest { get; set; }

    /// <summary>The real API call made through the app once it migrated the copy.</summary>
    public RehearsalQuery? Query { get; set; }
}

