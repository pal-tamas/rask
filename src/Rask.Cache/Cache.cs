using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Caching;

/// <summary>
///     Keeps the answer to a question that is slow to ask: a report, a call to a service. The app's own database holds it:
///     nothing to install or to run.
/// </summary>
/// <remarks>
///     <para>How long an answer is kept stands at the end of the line; without a word about it, 24 hours.</para>
///     <list type="table">
///         <listheader><term>Write</term><description>Kept</description></listheader>
///         <item><term><c>.For(10.Minutes)</c></term><description>that long from now</description></item>
///         <item><term><c>.Sliding(20.Minutes)</c></term><description>that long after it was last read</description></item>
///         <item><term><c>.Until(midnight)</c></term><description>until that moment</description></item>
///         <item><term><c>.Forever()</c></term><description>until <c>Cache.Forget(key)</c></description></item>
///     </list>
///     <para>
///         Every tenant has its own answers under the same key. An answer that differs from user to user has the user in its key.
///     </para>
///     <para>
///         A list a page shows is better read through a query, which asks again by itself after a save. To keep what a part of a page
///         draws, wrap it in <see href="https://rask.sh/docs/guides/cached-fragments/">Cached</see>.
///     </para>
///     <para><b>A trimmed app</b></para>
///     <para>
///         Values are kept as JSON. An app that is trimmed or compiled ahead of time names its serializer context once, in
///         <c>o.Json = AppJson.Default</c>, and lists each kept type on it with <c>[JsonSerializable(typeof(…))]</c>.
///     </para>
///     <para><b>Redis, when you run it already</b></para>
///     <para>
///         In a host assembled by hand, register the store and then <c>AddRaskCache()</c> with no context: <c>Cache.Remember</c> and the
///         rest stay as they are, and the database gets no table for it. How long an entry without a lifetime is kept is then the store's to say.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Taking it for a lock. Two readers who miss at the same moment may both ask, so what <c>Remember</c> runs must do no harm when
///         it runs twice.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// var rates = await Cache.Remember("rates", Rates.Load).For(10.Minutes);
///
/// await Cache.Set("greeting", "hello").For(1.Hour);
/// var greeting = await Cache.Get<string>("greeting");
/// await Cache.Forget("greeting");
///
/// public static class Rates
/// {
///     public static Task<Dictionary<string, decimal>> Load() =>
///         Task.FromResult(new Dictionary<string, decimal> { ["EUR"] = 1m });
/// }
///     ]]></code>
/// </example>
/// <page address="cache" title="Cache" group="Backend services" order="5" members="Cache" search="Cache in .NET kept in the app's own database" />
public static class Cache
{
    /// <summary>The value under <paramref name="key" />, or what <paramref name="load" /> returns, which is stored.</summary>
    public static Remembering<T> Remember<T>(string key, Func<Task<T>> load, CancellationToken cancellationToken = default) =>
        new(null, Key(key), Loader(load), default, cancellationToken);

    /// <inheritdoc cref="Remember{T}(string, Func{Task{T}}, CancellationToken)" />
    public static Remembering<T> Remember<T>(string key, Func<CancellationToken, Task<T>> load, CancellationToken cancellationToken = default) =>
        new(null, Key(key), load ?? throw new ArgumentNullException(nameof(load)), default, cancellationToken);

    /// <inheritdoc cref="Remember{T}(string, Func{Task{T}}, CancellationToken)" />
    public static Remembering<T> Remember<T>(string key, Func<T> load, CancellationToken cancellationToken = default) =>
        new(null, Key(key), Loader(load), default, cancellationToken);

    /// <summary>Stores <paramref name="value" /> under <paramref name="key" />.</summary>
    public static Setting<T> Set<T>(string key, T value, CancellationToken cancellationToken = default) =>
        new(null, Key(key), value, default, cancellationToken);

    /// <summary>The value stored under <paramref name="key" />, or <c>default</c> when there is none.</summary>
    public static Task<T?> Get<T>(string key, CancellationToken cancellationToken = default) =>
        Resolve().Get<T>(Key(key), Ambient.Or(cancellationToken));

    /// <summary>Removes <paramref name="key" />, so the next <c>Remember</c> loads it afresh.</summary>
    public static Task Forget(string key, CancellationToken cancellationToken = default) =>
        Resolve().Forget(Key(key), Ambient.Or(cancellationToken));

    /// <summary>
    ///     Whether Rask.Cache is registered at all. For an operator surface that renders "off" rather than
    ///     failing — <c>Rask.Dashboard</c> does exactly that. An app should not branch on this: a call with
    ///     nothing registered throws and names the registration that fixes it.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static bool IsOn =>
        Faked.Value is not null || Ambient.Services?.GetService<ICache>() is not null;

    /// <summary>What <c>Cache.Fake()</c> put in the way of the real cache, for this test's flow alone.</summary>
    internal static readonly AsyncLocal<ICache?> Faked = new();

    internal static ICache Resolve()
    {
        if (Faked.Value is { } fake)
        {
            return fake;
        }

        return Ambient.Reach<ICache>("Cache", "Program.cs says c.Data.Off()", "AddRaskCache<AppDbContext>()");
    }

    internal static Func<CancellationToken, Task<T>> Loader<T>(Func<Task<T>> load)
    {
        ArgumentNullException.ThrowIfNull(load);
        return _ => load();
    }

    internal static Func<CancellationToken, Task<T>> Loader<T>(Func<T> load)
    {
        ArgumentNullException.ThrowIfNull(load);
        return _ => Task.FromResult(load());
    }

    internal static string Key(string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        return key;
    }
}
