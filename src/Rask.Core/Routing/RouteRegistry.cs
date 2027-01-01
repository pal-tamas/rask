using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Rask.Core.Routing;

/// <summary>
///     The routes the code declares, and the tree a page is resolved against.
/// </summary>
/// <remarks>
///     <para>
///         What registers here — the generated per-assembly <c>__RaskRoutesRegistry</c>, the framework's own not-found
///         page, a direct <see cref="Add" /> — goes into the process's table: the routes are the code's, the same for
///         every host. What reads here reads the table of the work in progress (<see cref="RouteTable.Current" />): its
///         host's, which is the process's unless the host was built with one of its own, as a test builds it.
///     </para>
/// </remarks>
public static class RouteRegistry
{
    internal const string DefaultFallbackTemplate = "{**__rask_notfound}";

    /// <summary>
    ///     Whether <paramref name="fullTemplate" /> is the reserved catch-all a not-found page is
    ///     registered under. True for both the framework's own fallback page and a user
    ///     <c>[NotFound]</c> one — the generator registers the latter under the same template — so
    ///     a caller asking "did this path fall through?" gets one answer for both.
    /// </summary>
    /// <remarks>
    ///     An app that declares its own catch-all <c>[Route("/{**rest}")]</c> is deliberately
    ///     serving that path, so it is registered under its own template and is NOT a fallback.
    ///     That distinction is the whole reason this is a template check rather than a
    ///     "does the chain have a catch-all" one.
    /// </remarks>
    internal static bool IsFallbackTemplate(string fullTemplate) =>
        // Compared against the FLATTENED form, which is where callers get their template from.
        // RouteFlattener.Combine turns the raw registration "{**__rask_notfound}" into
        // "/{**__rask_notfound}", so comparing against the constant verbatim silently never
        // matches — the fallback page renders and the host still calls it a 200.
        string.Equals(fullTemplate.TrimStart('/'), DefaultFallbackTemplate, StringComparison.Ordinal);

    /// <summary>Adds <paramref name="registrations" /> to the process's routes, beside every group.</summary>
    public static void Add(IEnumerable<RouteRegistration> registrations) => RouteTable.Process.Add(registrations);

    /// <summary>
    ///     Says that <paramref name="member" /> of <paramref name="page" /> is no member of the address and writes one:
    ///     <c>bool Closed { get =&gt; !Open; set =&gt; Open = !value; }</c>. A control bound to it is heard as one bound to the address's own is.
    /// </summary>
    /// <remarks>Machinery: called by the code Rask generates for the page.</remarks>
    /// <param name="page">The page's type.</param>
    /// <param name="member">The member a control is bound to.</param>
    /// <param name="writes">The <c>[QueryParam]</c> members its setter writes.</param>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void Writes(Type page, string member, params string[] writes)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(member);
        ArgumentNullException.ThrowIfNull(writes);
        PageBinder.Writes(page, member, writes);
    }

    /// <summary>
    ///     Installs <paramref name="registrations" /> as the complete set owned by
    ///     <paramref name="groupKey" />, replacing any set previously registered under that key.
    ///     Generated per-assembly initializers call this (passing their own
    ///     <c>typeof(__RaskRoutesRegistry)</c>), so re-running one under hot reload swaps that
    ///     assembly's routes — picking up added, edited and deleted <c>[Route]</c> templates —
    ///     while leaving every other contributor, direct <see cref="Add" /> calls, and the
    ///     default fallback untouched.
    ///     <para>
    ///         The key is compared by reference and is never used for reflection, so it attracts
    ///         no trimmer analysis.
    ///     </para>
    /// </summary>
    public static void Replace(object groupKey, IEnumerable<RouteRegistration> registrations) =>
        RouteTable.Process.Replace(groupKey, registrations);

    /// <summary>The page the process's routes fall back to when nothing else matches.</summary>
    public static void SetDefaultFallback(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors |
                                    DynamicallyAccessedMemberTypes.PublicProperties)]
        Type pageType) =>
        RouteTable.Process.SetDefaultFallback(pageType);

    /// <summary>
    ///     The route table for a MOUNTED application: only the routes declared by
    ///     <paramref name="assembly" />.
    /// </summary>
    /// <remarks>
    ///     Registrations are grouped per assembly — the generated <c>__RaskRoutesRegistry</c> passes its own type as the
    ///     group key — so the boundary between the console at <c>/_rask</c> and the app around it is which assembly
    ///     DECLARED a route, not which path it happens to start with. A mounted app that declares no catch-all falls back
    ///     to the framework's own page.
    /// </remarks>
    public static IReadOnlyList<Route> BuildTree(Assembly assembly) => RouteTable.Current.BuildTree(assembly);

    /// <summary>The whole route table of the work in progress.</summary>
    public static IReadOnlyList<Route> BuildTree() => RouteTable.Current.BuildTree();

    /// <summary>
    ///     The route table for the HOST application: everything except the routes declared by
    ///     <paramref name="assembly" />.
    /// </summary>
    public static IReadOnlyList<Route> BuildTreeExcept(Assembly assembly) => RouteTable.Current.BuildTreeExcept(assembly);

    /// <inheritdoc cref="BuildTreeExcept(Assembly)" />
    public static IReadOnlyList<Route> BuildTreeExcept(IReadOnlyList<Assembly> assemblies) =>
        RouteTable.Current.BuildTreeExcept(assemblies);

    /// <summary>The cache key <see cref="BuildTreeExcept(IReadOnlyList{Assembly})" /> files a tree under.</summary>
    /// <remarks>
    ///     Order-independent, so two hosts listing the same mounts in a different order share an entry. Exposed so a
    ///     caller asking for the same set on every render — a session's Router, for one — computes it once instead of
    ///     joining and sorting names each time.
    /// </remarks>
    internal static string ExceptKey(IReadOnlyList<Assembly> assemblies) =>
        string.Join('|', assemblies.Select(a => a.FullName).OrderBy(n => n, StringComparer.Ordinal));

    /// <summary><see cref="BuildTreeExcept(IReadOnlyList{Assembly})" /> with its key already computed by <see cref="ExceptKey" />.</summary>
    internal static IReadOnlyList<Route> BuildTreeExcept(IReadOnlyList<Assembly> assemblies, string key) =>
        RouteTable.Current.BuildTreeExcept(assemblies, key);

    /// <summary>Moves whenever the table of the work in progress changes, or the work reads another table.</summary>
    internal static int Version => RouteTable.Current.Version;

    /// <inheritdoc cref="RouteTable.ParameterNamesOf" />
    internal static HashSet<string> ParameterNamesOf(Type pageType) => RouteTable.Current.ParameterNamesOf(pageType);

    /// <inheritdoc cref="RouteTable.TryGetLocalTemplate" />
    internal static bool TryGetLocalTemplate(Type pageType, out string template) =>
        RouteTable.Current.TryGetLocalTemplate(pageType, out template);
}
