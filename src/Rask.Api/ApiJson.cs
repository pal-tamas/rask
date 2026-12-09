using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using HttpJsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;

namespace Rask.Api;

// How an API's JSON is written: with the encoder the app gave ASP.NET (ConfigureHttpJsonOptions), and otherwise — no
// encoder, or the one ASP.NET's web default holds, which lets every character through, < included — with Rask's own:
// every letter as itself ("Kovács Árpád"), while <, >, &, ', ", ` and + stay escaped so an answer pasted into HTML
// cannot close a tag.
internal static class ApiJson
{
    internal static readonly JavaScriptEncoder Letters = JavaScriptEncoder.Create(LettersSettings());

    private static readonly JavaScriptEncoder? AspNetDefault = new HttpJsonOptions().SerializerOptions.Encoder;

    internal static JsonWriterOptions WriterOptions(HttpContext context)
    {
        var configured = context.RequestServices.GetService<IOptions<HttpJsonOptions>>()?.Value.SerializerOptions.Encoder;
        return new() { Encoder = configured is null || ReferenceEquals(configured, AspNetDefault) ? Letters : configured };
    }

    // Every Unicode range, with the HTML-sensitive characters forbidden by name.
    private static TextEncoderSettings LettersSettings()
    {
        var settings = new TextEncoderSettings(UnicodeRanges.All);
        settings.ForbidCharacters('<', '>', '&', '\'', '"', '`', '+');
        return settings;
    }
}
