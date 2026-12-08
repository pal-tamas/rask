using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using HttpJsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;

namespace Rask.Api;

// How an API's JSON is written: with the encoder the app gave ASP.NET (ConfigureHttpJsonOptions), and otherwise with
// Rask's own — every letter as itself ("Kovács Árpád", not "Kovács"), while <, >, &, ' and " stay escaped so an
// answer pasted into HTML cannot close a tag.
internal static class ApiJson
{
    internal static readonly JavaScriptEncoder Letters = JavaScriptEncoder.Create(UnicodeRanges.All);

    internal static JsonWriterOptions WriterOptions(HttpContext context) =>
        new() { Encoder = context.RequestServices.GetService<IOptions<HttpJsonOptions>>()?.Value.SerializerOptions.Encoder ?? Letters };
}
