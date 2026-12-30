using System.Runtime.InteropServices;
using DotNet.Testcontainers.Containers;
using Testcontainers.MsSql;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(Rask.Providers.E2E.Tests.ProviderServers))]

namespace Rask.Providers.E2E.Tests;

/// <summary>
///     One database server a provider leg runs against: a container of its own on Testcontainers, started the first
///     time a fact asks for it and shared by every class of the run. There is no hand-started server to point it at.
/// </summary>
/// <remarks>
///     <para>
///         The container starts in CI (<c>CI</c> / <c>GITHUB_ACTIONS</c>), or where <c>RASK_PROVIDERS_LOCAL=1</c> says
///         Docker may be used. Anywhere else the facts report SKIPPED with the reason — a dev machine never starts a
///         container unasked, and its tests never need one: everything provider-independent runs on SQLite.
///     </para>
///     <para>
///         <c>RASK_PROVIDERS_SERVERS</c> (a comma list: <c>postgres</c>, <c>sqlserver</c>) narrows which servers this
///         process may use. scripts/run-providers-local.sh runs SQL Server in a process of its own, because EF Core refuses
///         a process its twenty-first internal service provider and the three providers together are past twenty.
///     </para>
///     <para>
///         <c>RASK_PROVIDERS_POSTGRES=floor</c> runs the PostgreSQL facts on the oldest server Rask supports instead of
///         the newest: the script runs them once on each, so the floor https://rask.sh/docs/guides/data/ names stays proven.
///     </para>
///     <para>
///         A container that fails to start FAILS the facts that need it rather than skipping them: where one was asked
///         for, a missing server is a broken gate, not an absent one.
///     </para>
/// </remarks>
internal sealed class ProviderServer : IAsyncDisposable
{
    internal const string LocalVariable = "RASK_PROVIDERS_LOCAL";

    internal const string ServersVariable = "RASK_PROVIDERS_SERVERS";

    internal const string PostgresVersionVariable = "RASK_PROVIDERS_POSTGRES";

    // The newest PostgreSQL, and the oldest Rask supports: 18, the first whose LIKE takes a nondeterministic collation
    // (PostgresTextCollation refuses an older server). scripts/upstream/images.py moves the newest across majors and
    // the floor within its own, digest with tag.
    // FROM mirror.gcr.io, BY DIGEST (2026-12-21): Docker Hub's token endpoint answers 403 to anonymous pulls from shared
    // GitHub runners when it throttles (ci run 50718087095). Google's mirror of Docker Hub's official images needs no
    // token, and the digest makes every run start the very same image. scripts/run-providers-local.sh pulls these
    // strings before the tests, read from here.
    private const string PostgresNewest = "mirror.gcr.io/library/postgres:19.0-alpine@sha256:6b82e2d3451fb17269ec8993e3aaad8e02f8d729c8c207a0a3cb83a3e938b6b8";
    private const string PostgresFloor = "mirror.gcr.io/library/postgres:18.7-alpine@sha256:8b91ad9fee480dd9c050dd82285299bd6922db2a7cf19afb00fdb936ec561ce5";

    private readonly Lazy<string> _connectionString;
    private IDatabaseContainer? _container;

    private ProviderServer(string name, Func<IDatabaseContainer> container, string? hostCannot = null)
    {
        SkipReason = Skip(name, hostCannot);
        _connectionString = new Lazy<string>(() => Start(container));
    }

    /// <summary>
    ///     SQL Server 2022, the image CI ran by hand before; amd64 only. Its backup directory is a directory of this
    ///     machine's (<see cref="SqlServerBackupStaging" />), as a deployed app's staging directory is the host's: the backup
    ///     suite reads what the server writes there, and writes what it restores.
    /// </summary>
    internal static ProviderServer SqlServer { get; } = new(
        "sqlserver",
        static () => new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest")
            .WithBindMount(PrepareSqlServerBackupStaging(), "/var/opt/mssql/backup")
            .Build(),
        // Microsoft publishes the image for amd64 only, and on Apple Silicon it SEGFAULTS under emulation (exit 139 from
        // launch_sqlservr.sh, confirmed 2026-09-11): no point starting it there.
        RuntimeInformation.OSArchitecture == Architecture.X64
            ? null
            : $"the SQL Server image is amd64-only and crashes under emulation on {RuntimeInformation.OSArchitecture}");

    /// <summary>
    ///     PostgreSQL 19, or 18 under <c>RASK_PROVIDERS_POSTGRES=floor</c>: never older, as the text collations need 18.
    ///     Multi-arch.
    /// </summary>
    internal static ProviderServer Postgres { get; } = new(
        "postgres",
        static () => new PostgreSqlBuilder(PostgresImage).WithDatabase("rask").Build());

    /// <summary>Where the SQL Server container's backup directory is on this machine.</summary>
    internal static string SqlServerBackupStaging { get; } = Path.Combine(Path.GetTempPath(), "rask-mssql-backup-" + Environment.ProcessId);

    // Set-group-id and open to all, as https://rask.sh/docs/guides/database-backups/ has the host's: the server (uid 10001 in the container)
    // writes into it, and what it writes takes the directory's group — this process's — so it is readable here.
    private static string PrepareSqlServerBackupStaging()
    {
        Directory.CreateDirectory(SqlServerBackupStaging);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(SqlServerBackupStaging,
                UnixFileMode.SetGroup | UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                | UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute
                | UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute);
        }

        return SqlServerBackupStaging;
    }

    internal static string PostgresImage =>
        Environment.GetEnvironmentVariable(PostgresVersionVariable) switch
        {
            null or "" or "newest" => PostgresNewest,
            "floor" => PostgresFloor,
            var other => throw new InvalidOperationException(
                $"{PostgresVersionVariable}={other}: say newest (the default) or floor."),
        };

    /// <summary>Why the facts on this server are skipped, or <see langword="null" /> when it is there to run against.</summary>
    internal string? SkipReason { get; }

    internal bool Available => SkipReason is null;

    /// <summary>The server's connection string, its container started on the first call.</summary>
    internal string ConnectionString => _connectionString.Value;

    public async ValueTask DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }

    /// <summary>The servers <c>RASK_PROVIDERS_SERVERS</c> names, or null when it names none, so every server may be used.</summary>
    /// <exception cref="InvalidOperationException">
    ///     It names one that is not a server here: a misspelt name would otherwise skip every fact of the server it
    ///     meant, with nothing red (owner, 2026-12-21).
    /// </exception>
    internal static IReadOnlyList<string>? NamedServers(string? servers)
    {
        if (string.IsNullOrWhiteSpace(servers))
        {
            return null;
        }

        var named = servers.Split(',', StringSplitOptions.TrimEntries);
        var unknown = named.Where(static one => !Known.Contains(one, StringComparer.OrdinalIgnoreCase)).ToList();
        return unknown.Count == 0
            ? named
            : throw new InvalidOperationException(
                $"{ServersVariable}={servers} names {string.Join(", ", unknown.Select(static one => $"'{one}'"))}, which is no "
                + $"server here: say a comma list of {string.Join(", ", Known)}.");
    }

    // A property, not a field: the servers above are built, and ask this, before a field below them would be set.
    private static string[] Known => ["postgres", "sqlserver"];

    private static string? Skip(string name, string? hostCannot)
    {
        if (NamedServers(Environment.GetEnvironmentVariable(ServersVariable)) is { } servers
            && !servers.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            return $"{ServersVariable}={string.Join(',', servers)}: this process does not run against {name}.";
        }

        if (!InCi && Environment.GetEnvironmentVariable(LocalVariable) != "1")
        {
            return $"Runs in CI on Testcontainers; set {LocalVariable}=1 to run here (needs Docker).";
        }

        return hostCannot is null ? null : $"Not run on this host: {hostCannot}. CI runs it.";
    }

    private static bool InCi =>
        !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CI"))
        || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));

    private string Start(Func<IDatabaseContainer> create)
    {
        var container = create();
        _container = container;
        // A Lazy's factory is synchronous; the start runs on the pool so no test's context is blocked under it.
        Task.Run(() => container.StartAsync()).GetAwaiter().GetResult();
        return container.GetConnectionString();
    }
}

/// <summary>Stops the servers this run started, once every class is done.</summary>
public sealed class ProviderServers : IAsyncDisposable
{
    public async ValueTask DisposeAsync()
    {
        await ProviderServer.SqlServer.DisposeAsync();
        await ProviderServer.Postgres.DisposeAsync();
    }
}
