using System.Collections.Concurrent;
using System.ComponentModel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.AspNetCore.Routing.Template;

namespace Rask.Api;

/// <summary>
///     The <see cref="Api" /> classes every loaded assembly declared, filled by the module initializer the generator
///     emits beside them and read when the host maps its endpoints.
/// </summary>
/// <remarks>
///     Keyed by the emitting assembly's marker type, so an assembly loaded twice — a test host per test — replaces its
///     own entry instead of mapping each route twice.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class ApiRegistry
{
    private static readonly ConcurrentDictionary<Type, Entry> Entries = new();

    // The [External] classes' patterns under an inside address, matched by the caller guard before routing. Rebuilt
    // when an assembly replaces its entry.
    private static TemplateMatcher[]? _external;

    /// <summary>Every registered API, across assemblies.</summary>
    public static IReadOnlyList<ApiRoute> All => [.. Entries.Values.SelectMany(static e => e.Routes)];

    /// <summary>
    ///     The OpenAPI document of every API under <c>/external/</c>, or null when no assembly declared one. One
    ///     document per assembly; an app has one.
    /// </summary>
    public static string? OpenApi => Entries.Values.Select(static e => e.OpenApi).FirstOrDefault(static d => d is not null);

    /// <summary>Records what one assembly declared, replacing what it recorded before.</summary>
    /// <param name="owner">The generated marker type of the declaring assembly.</param>
    /// <param name="routes">Its APIs.</param>
    /// <param name="openApi">Its outside APIs as an OpenAPI 3.1 document, or null when it has none.</param>
    public static void Replace(Type owner, IReadOnlyList<ApiRoute> routes, string? openApi)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(routes);

        Entries[owner] = new Entry(routes, openApi);
        Volatile.Write(ref _external, null);
    }

    // Whether an [External] class's route has the path's shape. Before routing, so a shape only: the endpoint routing
    // picks is checked again after it (ApiCallers.ExternalOnly), and an inside endpoint of the same shape answers 404.
    internal static bool MayBeExternal(PathString path)
    {
        var matchers = Volatile.Read(ref _external) ?? Build();
        if (matchers.Length == 0)
        {
            return false;
        }

        foreach (var matcher in matchers)
        {
            if (matcher.TryMatch(path, new RouteValueDictionary()))
            {
                return true;
            }
        }

        return false;
    }

    private static TemplateMatcher[] Build()
    {
        var built = All
            .Where(static r => r.External && !ApiAddress.IsExternal(r.Pattern))
            .Select(static r => new TemplateMatcher(new RouteTemplate(RoutePatternFactory.Parse(r.Pattern)), new RouteValueDictionary()))
            .ToArray();
        Volatile.Write(ref _external, built);
        return built;
    }

    private sealed record Entry(IReadOnlyList<ApiRoute> Routes, string? OpenApi);
}
