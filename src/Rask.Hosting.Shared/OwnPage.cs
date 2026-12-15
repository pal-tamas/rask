using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Rask.Hosting.Shared;

// Whether a request comes from a page this host served — for Rask's OWN inside endpoints only (Rask.Auth's /api/auth
// group, the tenant choice). The app's minimal APIs and controllers are never looked at: Rask intercepts no route an
// app maps, whatever its address.
//
// "The app's own page" is three things a page this host served has and another caller does not: the browser says the
// request came from this origin (Origin/Referer and Sec-Fetch-Site), the page cookie a page response set is sent back,
// and the same value is echoed in the `rask-page` header — which only script running on this origin can read from the
// cookie and set (a double submit; the cookie is __Host- prefixed over HTTPS, so no sibling subdomain can plant one).
// Rask's own clients send it themselves: rask.js for every same-origin fetch, the WebAssembly host's HttpClient for
// every request.
//
// There is no IP rule. Behind a proxy every caller is the proxy, and X-Forwarded-For is whatever the caller wrote.
internal static class OwnPage
{
    internal const string Header = "rask-page";
    internal const string Cookie = "rask-page";
    internal const string SecureCookie = "__Host-rask-page";

    /// <summary>Hands every page response the cookie its script echoes. Intercepts nothing. Safe to call more than once.</summary>
    internal static void Register(IServiceCollection services) =>
        services.TryAddEnumerable(ServiceDescriptor.Transient<IStartupFilter, Startup>());

    /// <summary>
    ///     Answers 404 to any caller but the app's own page, on Rask's own endpoints <paramref name="builder" /> maps —
    ///     in a host that hands the page cookie out (<c>AddRask</c>, <c>AddRaskSpaHost</c>); a host with neither has no
    ///     page to prove, and is left as it was. An endpoint filter, so it reaches handlers mapped as a
    ///     <see cref="Delegate" />, not as a RequestDelegate.
    /// </summary>
    internal static TBuilder Only<TBuilder>(TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.AddEndpointFilterFactory(static (factory, next) =>
            IsHandedOut(factory.ApplicationServices)
                ? context => Allows(context.HttpContext.Request)
                    ? next(context)
                    : ValueTask.FromResult<object?>(Results.NotFound())
                : next);

    /// <summary>Whether this host hands out the page cookie — whichever Rask host's copy of this class registered it.</summary>
    internal static bool IsHandedOut(IServiceProvider services) =>
        services.GetServices<IStartupFilter>().Any(static filter => string.Equals(filter.GetType().FullName, typeof(Startup).FullName, StringComparison.Ordinal));

    internal static bool Allows(HttpRequest request) => Allows(request, request.Headers[Header].ToString());

    /// <summary>
    ///     The same check for a plain form the page posted — a sign-out the frame's row submits (rask-post.ts): the echo
    ///     is the header when a script sent one, else the form's <c>rask-page</c> field. A form is read only when the
    ///     request says it is one, so any other body is left for the endpoint.
    /// </summary>
    internal static async Task<bool> AllowsPostAsync(HttpRequest request)
    {
        var echoed = request.Headers[Header].ToString();
        if (echoed.Length == 0 && request.HasFormContentType)
        {
            var form = await request.ReadFormAsync(request.HttpContext.RequestAborted).ConfigureAwait(false);
            echoed = form[Cookie].ToString();
        }

        return Allows(request, echoed);
    }

    /// <summary>
    ///     The same check with the echo carried elsewhere than the header: a WebSocket's <c>hello</c> (an upgrade
    ///     cannot carry a header a script sets) — the cookie and the origin are still the request's own.
    /// </summary>
    internal static bool Allows(HttpRequest request, string echoed)
    {
        var site = request.Headers["Sec-Fetch-Site"].ToString();
        if (site.Length > 0 && !string.Equals(site, "same-origin", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!SameOrigin.Allows(request) || PageCookie(request) is not { Length: > 0 } cookie)
        {
            return false;
        }

        return echoed.Length == cookie.Length
               && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(echoed), Encoding.ASCII.GetBytes(cookie));
    }

    private static string? PageCookie(HttpRequest request)
    {
        if (request.Cookies.TryGetValue(SecureCookie, out var secure) && secure is { Length: > 0 })
        {
            return secure;
        }

        return request.Cookies.TryGetValue(Cookie, out var plain) ? plain : null;
    }

    // Ahead of everything but the proxy headers (registered first, so outermost): the scheme it reads is the one the
    // proxy says the browser used.
    private sealed class Startup : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(static (context, nextStep) =>
            {
                HandPageCookie(context);
                return nextStep(context);
            });
            next(app);
        };

        // A page response hands the browser the cookie its script echoes. Only on a page (an HTML answer), and only when
        // the request did not bring one, so a page load never changes the value under another open tab.
        private static void HandPageCookie(HttpContext context)
        {
            if (!HttpMethods.IsGet(context.Request.Method) || PageCookie(context.Request) is { Length: > 0 })
            {
                return;
            }

            context.Response.OnStarting(static state =>
            {
                var http = (HttpContext)state;
                if (http.Response.ContentType?.StartsWith("text/html", StringComparison.OrdinalIgnoreCase) == true)
                {
                    var secure = http.Request.IsHttps;
#pragma warning disable S3330, S2092 // a page proof, never a credential: script-readable by design (the echo IS the proof), and Secure follows the scheme so plain-http dev hosts keep it
                    http.Response.Cookies.Append(secure ? SecureCookie : Cookie, NewValue(), new CookieOptions
                    {
                        Path = "/",
                        Secure = secure,
                        SameSite = SameSiteMode.Strict,
                        // Read by the page's own script, which echoes it: that echo is the proof.
                        HttpOnly = false,
                        IsEssential = true,
                    });
#pragma warning restore S3330, S2092
                }

                return Task.CompletedTask;
            }, context);
        }

        private static string NewValue() =>
            Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
