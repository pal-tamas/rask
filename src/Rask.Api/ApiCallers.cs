using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Rask.Hosting.Shared;

namespace Rask.Api;

// Who may call an API, decided by its address before anything else runs:
//
//   • not an API (no `api` segment)     → untouched; a page it serves is handed the page cookie
//   • under /external/                  → anyone; the API's own [Authorize] decides
//   • an [External] class's route       → anyone too: the one explicit exception, checked again after routing
//   • every other API                   → only the app's own page, and 404 for everyone else
//
// "The app's own page" is three things a page this host served has and another caller does not: the browser says the
// request came from this origin (Origin/Referer and Sec-Fetch-Site), the page cookie a page response set is sent back,
// and the same value is echoed in the `rask-page` header — which only script running on this origin can read from the
// cookie and set (a signed double submit, without the signing: the cookie is __Host- prefixed over HTTPS, so no sibling
// subdomain can plant one). Rask's own clients send it themselves: rask.js for every same-origin fetch to an API, the
// WebAssembly host's HttpClient for every request.
//
// There is no IP rule. Behind a proxy every caller is the proxy, and X-Forwarded-For is whatever the caller wrote; a
// loopback exception would open the inside API to anyone who types `X-Forwarded-For: 127.0.0.1`.
internal static class ApiCallers
{
    internal const string Header = "rask-page";
    internal const string Cookie = "rask-page";
    internal const string SecureCookie = "__Host-rask-page";

    internal static Task Guard(HttpContext context, RequestDelegate next)
    {
        if (!ApiAddress.IsApi(context.Request.Path))
        {
            HandPageCookie(context);
            return next(context);
        }

        if (ApiAddress.IsExternal(context.Request.Path) || IsOwnPage(context.Request))
        {
            return next(context);
        }

        // An inside address that has an [External] class's shape: let routing choose, and answer 404 unless what it
        // chose is that class (an inside endpoint of the same shape stays inside).
        if (ApiRegistry.MayBeExternal(context.Request.Path))
        {
            context.Features.Set(ExternalOnly.Instance);
            return next(context);
        }

        return ApiProblem.NotFound(context);
    }

    // Let in only for an [External] endpoint: true when the endpoint routing chose may not answer this caller.
    internal static bool Unproven(HttpContext context) => context.Features.Get<ExternalOnly>() is not null;

    // After routing, for every endpoint of the app (an Api class's own handler checks itself as well).
    internal static Task AfterRouting(HttpContext context, RequestDelegate next) =>
        Unproven(context) && context.GetEndpoint()?.Metadata.GetMetadata<ExternalAttribute>() is null
            ? ApiProblem.NotFound(context)
            : next(context);

    internal static bool IsOwnPage(HttpRequest request)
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

        var echoed = request.Headers[Header].ToString();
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

    // A page response hands the browser the cookie its script echoes. Only on a page (an HTML answer), and only when the
    // request did not bring one, so a page load never changes the value under another open tab.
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

    // Ahead of everything but the proxy headers (registered first, so outermost): the address and origin it compares are
    // the ones the proxy says the browser used.
    private sealed class ExternalOnly
    {
        internal static readonly ExternalOnly Instance = new();
    }

    internal sealed class Startup : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(static (context, nextStep) => Guard(context, nextStep));
            next(app);
        };
    }
}
