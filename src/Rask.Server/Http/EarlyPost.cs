using System.Net;
using Microsoft.AspNetCore.Http;
using Rask.Core.Globalization;
using Rask.Core.Live;

namespace Rask.Server.Http;

/// <summary>
///     What a post to a page is answered with that is refused before the page is opened: it is no form, it comes from another site, or it is too long. Nothing of
///     the app runs, what was sent is not read, and the reader is told so in a sentence.
/// </summary>
/// <remarks>
///     It asks for no antiforgery token because there is nothing to forge: whoever sends it, from wherever, changes nothing. An endpoint of the app's own at
///     the address is asked first.
/// </remarks>
internal static class EarlyPost
{
    /// <summary>Refuses the post: in a sentence for a reader, with the status alone for a program.</summary>
    /// <param name="context">The post.</param>
    /// <param name="status">What it is refused with; a post that is no form's is a method the page does not take.</param>
    public static async Task Answer(HttpContext context, int status = StatusCodes.Status405MethodNotAllowed)
    {
        var response = context.Response;
        response.StatusCode = status;
        if (status == StatusCodes.Status405MethodNotAllowed)
        {
            response.Headers.Allow = "GET";
        }

        response.Headers.CacheControl = "no-store";
        if (!context.Request.Headers.Accept.ToString().Contains("text/html", StringComparison.OrdinalIgnoreCase))
        {
            return; // a program, which reads the status
        }

        var (language, said, again) = Words(context);
        RaskEndpointExtensions.ApplyPageSecurityHeaders(response.Headers);
        response.ContentType = "text/html; charset=utf-8";
        // One slash: a page that takes any path is asked for //elsewhere.example too, and as a link that is another host.
        var page = WebUtility.HtmlEncode("/" + (context.Request.PathBase + context.Request.Path + context.Request.QueryString).TrimStart('/'));
        await response.WriteAsync(
            $"""
             <!doctype html>
             <html lang="{WebUtility.HtmlEncode(language)}">
             <meta charset="utf-8">
             <meta name="viewport" content="width=device-width, initial-scale=1">
             <meta name="color-scheme" content="light dark">
             <title>{WebUtility.HtmlEncode(said)}</title>
             <body style="font:16px/1.5 system-ui;max-width:38rem;margin:4rem auto;padding:0 1rem">
             <p>{WebUtility.HtmlEncode(said)}</p>
             <p><a href="{page}">{WebUtility.HtmlEncode(again)}</a></p>
             """,
            context.RequestAborted).ConfigureAwait(false);
    }

    private static (string Language, string Said, string Again) Words(HttpContext context)
    {
        ServerCultureNegotiation.Apply(
            context.RequestServices, ServerCultureNegotiation.TryNegotiate(context.Request, context.RequestServices, out var negotiated) ? negotiated : null);
        using var culture = RaskCultureScope.PushFrom(context.RequestServices);
        return (RaskCulture.CurrentUI.Name,
            RaskStrings.Get(RaskString.SentTooEarly, EarlySubmit.English),
            RaskStrings.Get(RaskString.SentTooEarlyAgain, "Open the page again"));
    }
}
