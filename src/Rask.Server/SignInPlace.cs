using Rask.Core.Authentication;
using Rask.Core.Routing;

namespace Rask.Server;

/// <summary>
///     Where a reader nobody signed in is sent, from a first request and from an open page alike: the app's own page at the
///     address the host's authentication names, else its page at <see cref="SignInPage" />'s, else the page the host has
///     outside the app.
/// </summary>
/// <param name="path">The app's sign-in page, as its routes know it.</param>
/// <param name="host">The sign-in page the host's authentication names, or null.</param>
/// <param name="routes">The route table of the application that owns <paramref name="path" />.</param>
internal sealed class SignInPlace(string path, HostSignInPage? host, Func<IReadOnlyList<Route>> routes)
{
    /// <summary>The app's sign-in page, as its routes know it — whether or not it has one there (<see cref="IsInTheApp" />).</summary>
    public string Path => path;

    /// <summary>The sign-in page the host's authentication names, or null.</summary>
    public HostSignInPage? Host => host;

    /// <summary>Whether the app has a page at <see cref="Path" />: one it shows in place.</summary>
    public bool IsInTheApp => HasPageAt(path, routes());

    /// <summary>Whether <paramref name="routePath" /> is the sign-in page.</summary>
    public bool IsAt(string routePath) =>
        string.Equals(ChallengeReturnUrl.PathOf(routePath), path, StringComparison.OrdinalIgnoreCase);

    /// <summary>The sign-in page of the app whose services are <paramref name="services" />.</summary>
    /// <param name="services">The app's services.</param>
    /// <param name="tableFor">The route table of the application a path belongs to.</param>
    /// <param name="pathBase">Where the app is mounted: a host names its page by the whole address.</param>
    public static async ValueTask<SignInPlace> FindAsync(
        IServiceProvider services, Func<string, Func<IReadOnlyList<Route>>> tableFor, string pathBase)
    {
        var host = await HostSignInPage.FindAsync(services).ConfigureAwait(false);
        if (host is not null)
        {
            var named = InTheApp(host.Path, pathBase);
            var table = tableFor(named);
            if (HasPageAt(named, table()))
            {
                return new SignInPlace(named, host, table);
            }
        }

        var own = SignInPage.PathIn(services);
        return new SignInPlace(own, host, tableFor(own));
    }

    /// <summary>Whether <paramref name="routes" /> has a page at <paramref name="path" />. A catch-all that answers "nothing here" is not one.</summary>
    internal static bool HasPageAt(string path, IReadOnlyList<Route> routes) =>
        RouteResolver.TryResolve(routes, path, out _, out var notFound) && !notFound;

    private static string InTheApp(string hostPath, string pathBase)
    {
        var path = ChallengeReturnUrl.PathOf(hostPath);
        return pathBase.Length > 0 && path.StartsWith(pathBase + "/", StringComparison.OrdinalIgnoreCase) ? path[pathBase.Length..] : path;
    }
}
