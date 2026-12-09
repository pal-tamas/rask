using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace Rask.Api;

// Which of an operation's [Produces] content types answers a request, chosen as MVC chooses for a string: the request's
// Accept in order of quality, each against the declared types in their order; an Accept naming */* (a browser's) says
// nothing, as MVC's RespectBrowserAcceptHeader = false has it; and with no match the text one, as StringOutputFormatter
// is the first formatter asked.
internal static class ApiContentTypes
{
    private const string Text = "text/plain";

    internal static string Choose(HttpRequest request, IReadOnlyList<string> produces)
    {
        var accept = request.GetTypedHeaders().Accept;
        if (accept.Count > 0 && !accept.Any(static a => a.MatchesAllTypes)
            && accept.Where(static a => a.Quality is not 0d)
                .OrderByDescending(static a => a.Quality ?? 1)
                .SelectMany(accepted => produces.Where(produced => new MediaTypeHeaderValue(produced).IsSubsetOf(accepted)))
                .FirstOrDefault() is { } chosen)
        {
            return chosen;
        }

        return produces.FirstOrDefault(static p => string.Equals(p, Text, StringComparison.OrdinalIgnoreCase)) ?? produces[0];
    }

    internal static bool IsJson(string mediaType) =>
        mediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase)
        || mediaType.Equals("text/json", StringComparison.OrdinalIgnoreCase)
        || mediaType.EndsWith("+json", StringComparison.OrdinalIgnoreCase);
}
