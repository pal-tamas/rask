using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Logging;

/// <summary>
///     The app's log, kept where you can search it: thirty days of it, on the dashboard and in code. What you write with an
///     <c>ILogger</c> is there tomorrow, after a restart too.
/// </summary>
/// <remarks>
///     <para>
///         Nothing to turn on. On SQLite it is a file of its own, <c>Rask:ConnectionStrings:Logs</c>, made at the first line; on
///         PostgreSQL and SQL Server a table of the app's database, which comes with its migrations. What a line was written within,
///         <c>logger.BeginScope("order {Order}", id)</c>, is kept beside it and can be searched for.
///     </para>
///     <para><b>Less noise</b></para>
///     <para>
///         <c>Logging:LogLevel</c> in <c>appsettings.json</c> decides first, for every place a line goes to; <c>Rask:Logs</c> can only keep
///         less of what is left. The usual line is
///         <c>"Microsoft.EntityFrameworkCore.Database.Command": "Warning"</c>: without it every query is a line.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         A password or a token in a message or in a scope. The log keeps it for thirty days, and whoever may open the dashboard reads it.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// using Microsoft.Extensions.Logging;
/// using Rask.Logging;
///
/// var page = await Logs.Search(new LogQuery { MinimumLevel = LogLevel.Warning, Search = "payment" });
/// foreach (var entry in page.Entries)
/// {
///     Console.WriteLine($"{entry.Category}: {entry.Message}");
/// }
///
/// await Logs.Trim().OlderThan(7.Days);
///     ]]></code>
/// </example>
/// <page address="logging" title="The log" group="Deploy &amp; operate" order="8" steps="none" description="Keep a .NET app's log in SQLite or its own database, thirty days of it: search by level, words and scope in code or on the dashboard, with no service beside it." members="Logs LogQuery" search="Keep and search the log of a .NET app in SQLite" />
public static class Logs
{
    /// <summary>One page of entries matching <paramref name="query" />, newest first.</summary>
    /// <param name="query">The filter. Every property is optional.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public static Task<LogPage> Search(LogQuery query, CancellationToken cancellationToken = default) =>
        Resolve().Search(query, Ambient.Or(cancellationToken));

    /// <summary>The distinct categories currently stored, ordered, for a filter dropdown.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    public static Task<IReadOnlyList<string>> Categories(CancellationToken cancellationToken = default) =>
        Resolve().Categories(Ambient.Or(cancellationToken));

    /// <summary>How many entries the store currently holds.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    public static Task<long> Count(CancellationToken cancellationToken = default) =>
        Resolve().Count(Ambient.Or(cancellationToken));

    /// <summary>
    ///     Enforces retention: <c>await Logs.Trim().OlderThan(30.Days)</c>,
    ///     <c>.KeepingNewest(100_000)</c>, or both. Nothing is removed until it is awaited, and a
    ///     <c>Trim()</c> with neither step removes nothing.
    /// </summary>
    /// <param name="cancellationToken">Cancels the trim.</param>
    public static Trimming Trim(CancellationToken cancellationToken = default) =>
        new(null, null, null, cancellationToken);

    /// <summary>Deletes every stored entry.</summary>
    /// <param name="cancellationToken">Cancels the delete.</param>
    public static Task Clear(CancellationToken cancellationToken = default) =>
        Resolve().Clear(Ambient.Or(cancellationToken));

    /// <summary>
    ///     Whether a log store is registered at all. For an operator surface that renders "logging is off"
    ///     rather than failing — <c>Rask.Dashboard</c>'s Logs page does exactly that. An app should not
    ///     branch on this: a call with no store throws and names the registration that fixes it.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static bool IsOn =>
        Faked.Value is not null || Ambient.Services?.GetService<ILogs>() is not null;

    /// <summary>What <c>Logs.Fake()</c> put in the way of the real store, for this test's flow alone.</summary>
    internal static readonly AsyncLocal<ILogs?> Faked = new();

    internal static ILogs Resolve()
    {
        if (Faked.Value is { } fake)
        {
            return fake;
        }

        return Ambient.Reach<ILogs>("Logs", "Program.cs says c.Data.Off() on a PostgreSQL or SQL Server database", "AddRaskLogging<AppDbContext>()");
    }
}
