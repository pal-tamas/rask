using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Hosting.Shared;

/// <summary>
///     What keeps another site from acting as your visitor, and what is left for you to set: the proxy in front, the content security
///     policy, a limit on open pages.
/// </summary>
/// <remarks>
///     <para>
///         The session is a cookie no script can read. A live connection and a sign-in are taken only from a page of the app's own address,
///         and a page answers only to whom it was drawn for. A way back after signing in stays within the app.
///     </para>
///     <para>
///         A form sent by a browser without script is taken only from a page of the app's own address, and only with the sealed field that page was given: for that reader,
///         that page and that tenant, for an hour, once in one running app. What must never happen twice needs a rule in the database.
///     </para>
///     <para><b>Behind a proxy</b></para>
///     <para>
///         The app compares its address with the one the browser names. When a proxy stands in front, tell it which that is, or every
///         connection is refused with 403. <c>rask deploy</c> does it for you.
///     </para>
///     <list type="table">
///         <listheader><term>Setting</term><description>When</description></listheader>
///         <item><term><c>Rask:BehindProxy</c></term><description>the proxy is yours and says the address it was asked for, in <c>X-Forwarded-Host</c> and <c>X-Forwarded-Proto</c></description></item>
///         <item><term><c>Rask:PublicOrigin</c></term><description>it does not: name the address, <c>https://shop.example.com</c>; several with commas</description></item>
///     </list>
///     <para><b>A content security policy</b></para>
///     <para>
///         Rask runs under a strict one. Its scripts are files of the app; only an inline <c>Style(…)</c> needs <c>'unsafe-inline'</c>, for
///         styles alone. An app in the browser also needs <c>'wasm-unsafe-eval'</c> for its scripts.
///     </para>
///     <para><b>Before you go live</b></para>
///     <list type="bullet">
///         <item><description>The app is reached over HTTPS alone: the session's cookie is sent no other way.</description></item>
///         <item><description><c>Rask:Live:MaxSessions</c> is set, and the proxy limits how fast one address may ask.</description></item>
///         <item><description><c>Rask:Auth:Registration</c> says who may make an account.</description></item>
///         <item><description><c>Rask:Auth:RequireConfirmedEmail</c> is on, once mail works: without it the register page tells whether an address has an account.</description></item>
///         <item><description>A sign-in of your own writes <c>ClaimTypes.NameIdentifier</c>: an open page is given back to its reader by it. Without one, two people whose sign-ins say the same are one to the app.</description></item>
///         <item><description>What is secret is in the environment: see <see href="https://rask.sh/docs/secrets/">secrets</see>.</description></item>
///     </list>
///     <para><b>The common mistake</b></para>
///     <para>
///         Turning <c>Rask:BehindProxy</c> on where the app can be reached past the proxy. A visitor may then claim any address as theirs.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// var app = WebApplication.Create();
/// app.Use(async (context, next) =>
/// {
///     context.Response.Headers.ContentSecurityPolicy =
///         "default-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; base-uri 'self'; frame-ancestors 'none'";
///     await next();
/// });
///     ]]></code>
/// </example>
/// <page address="authentication-hardening" title="Security of a live app" group="Auth" order="5" steps="none" search="Security settings of a C# web app in production" />
internal static class SameOrigin
{
    /// <summary>The app's public origin(s), comma-separated: <c>https://app.example.com</c>.</summary>
    public const string PublicOriginSetting = "Rask:PublicOrigin";

    /// <summary>The auth battery's public origin, which <c>rask deploy --domain</c> sets; read when the general one is unset.</summary>
    public const string AuthPublicOriginSetting = "Rask:Auth:PublicOrigin";

    /// <summary>
    /// True when the request carries no <c>Origin</c>/<c>Referer</c> (a non-browser client, or a
    /// same-origin fetch that omits it), or one that is the request's own origin — the same scheme, host
    /// and port — or one of the app's configured public origins.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The host alone was not enough: another app on the same machine — <c>http://app:8081</c> beside
    /// <c>https://app</c>, a dev server on another port — is another origin, and was let in.
    /// </para>
    /// <para>
    /// Behind a proxy the request is compared as the proxy says it was made when its headers are trusted
    /// (<c>Rask:BehindProxy</c>, ForwardedHeaders). A proxy that says too little — TLS ended in front, a
    /// <c>Host</c> rewritten — is named instead: <c>Rask:PublicOrigin</c> (or the auth battery's
    /// <c>Rask:Auth:PublicOrigin</c>) lists the origins the app's pages are served from, and a browser on one
    /// of them is let in whatever the request looks like behind it.
    /// </para>
    /// </remarks>
    public static bool Allows(HttpRequest request)
    {
        var origin = request.Headers.Origin.ToString();
        if (string.IsNullOrEmpty(origin))
        {
            var referer = request.Headers.Referer.ToString();
            if (string.IsNullOrEmpty(referer))
            {
                return true;
            }

            origin = referer;
        }

        if (!Uri.TryCreate(origin, UriKind.Absolute, out var originUri))
        {
            return false;
        }

        return IsRequestsOwn(request, originUri) || IsPublic(request, originUri);
    }

    private static bool IsRequestsOwn(HttpRequest request, Uri origin)
    {
        // request.Host.Host is the host without the port (empty if the Host header is missing/malformed).
        var selfHost = request.Host.Host;
        if (string.IsNullOrEmpty(selfHost)
            || !string.Equals(origin.Host, selfHost, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(origin.Scheme, request.Scheme, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var selfPort = request.Host.Port ?? (request.IsHttps ? 443 : 80);
        return origin.Port == selfPort;
    }

    private static bool IsPublic(HttpRequest request, Uri origin)
    {
        var configuration = request.HttpContext.RequestServices?.GetService<IConfiguration>();
        var configured = configuration?[PublicOriginSetting] is { Length: > 0 } general
            ? general
            : configuration?[AuthPublicOriginSetting];
        if (string.IsNullOrWhiteSpace(configured))
        {
            return false;
        }

        foreach (var entry in configured.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (Uri.TryCreate(entry, UriKind.Absolute, out var allowed)
                && string.Equals(allowed.Scheme, origin.Scheme, StringComparison.OrdinalIgnoreCase)
                && string.Equals(allowed.Host, origin.Host, StringComparison.OrdinalIgnoreCase)
                && allowed.Port == origin.Port)
            {
                return true;
            }
        }

        return false;
    }
}
