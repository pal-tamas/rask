using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Rask.Core.Live;

namespace Rask.Site;

/// <summary>
///     The text of each page of the docs, beside the page: <c>docs/routing/article.html</c>. The publish draws it once, into the page, and cuts it out again here;
///     the app fetches it as a reader moves there, and carries neither the Markdown nor what reads it. Run from source and in the tests, the app draws them itself.
///     A page with live examples between its text has it in pieces: <c>docs/components/button/pieces.html</c>.
/// </summary>
internal static partial class PageTexts
{
    /// <summary>The list of them all with a mark that changes with the text: what texts.js keeps for a reader who goes offline.</summary>
    internal const string List = "docs/articles.json";

    // In the files: between a text and its sections, and before each piece's name.
    private const string ThenSections = "<!--sections-->";
    private const string ThenPiece = "<!--piece:";
    private const string NameEnd = "-->";

    private static readonly Dictionary<string, PageTextParts> Known = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, PagePieces> KnownPieces = new(StringComparer.Ordinal);

    /// <summary>Whether the texts are fetched, as in the published app: set as it is published, so that the other way is trimmed away.</summary>
    [FeatureSwitchDefinition("Rask.Site.TextsAreFetched")]
    [SupportedOSPlatformGuard("browser")]
    internal static bool AreFetched => AppContext.TryGetSwitch("Rask.Site.TextsAreFetched", out var fetched) && fetched;

    /// <summary>The id of the element a page's text stands in, when it is one.</summary>
    internal static string TextId(string address) => "text-" + address.Trim('/').Replace('/', '-');

    /// <summary>The id of the element the links to a page's sections stand in.</summary>
    internal static string SectionsId(string address) => "sections-" + TextId(address);

    /// <summary>The id of the element a piece stands in: <c>/docs/components/button~0</c>.</summary>
    internal static string PieceId(string address, string name) => $"{address}~{name}";

    /// <summary>The parts of a page that is known already, or null.</summary>
    internal static PageTextParts? Find(string address) => Known.GetValueOrDefault(address);

    internal static void Keep(string address, PageTextParts parts) => Known[address] = parts;

    /// <summary>The pieces of a page that is known already, or null.</summary>
    internal static PagePieces? FindPieces(string address) => KnownPieces.GetValueOrDefault(address);

    internal static void KeepPieces(string address, PagePieces pieces) => KnownPieces[address] = pieces;

    /// <summary>The parts of the page at <paramref name="address" />, from beside it.</summary>
    /// <param name="get">What answers with the file at an address (<see cref="PublishedPage.Get" />).</param>
    /// <param name="address">The page's.</param>
    /// <exception cref="IOException">They cannot be had: no connection, or no such file.</exception>
    internal static async Task<PageTextParts> Fetch(Func<string, Task<string>> get, string address)
    {
        var file = await get($"{LiveOptions.PathBase}/{TextFile(address)}").ConfigureAwait(true);
        var parts = file.Split(ThenSections) is [var text, var sections] ? new PageTextParts(text, sections) : throw new IOException($"{TextFile(address)} is no text of a page.");
        Keep(address, parts);
        return parts;
    }

    /// <summary>The pieces of the page at <paramref name="address" /> and its sections, from beside it.</summary>
    /// <param name="get">What answers with the file at an address (<see cref="PublishedPage.Get" />).</param>
    /// <param name="address">The page's.</param>
    /// <exception cref="IOException">They cannot be had: no connection, or no such file.</exception>
    internal static async Task<PagePieces> FetchPieces(Func<string, Task<string>> get, string address)
    {
        var file = await get($"{LiveOptions.PathBase}/{PiecesFile(address)}").ConfigureAwait(true);
        if (file.Split(ThenSections) is not [var text, var sections] || !text.StartsWith(ThenPiece, StringComparison.Ordinal))
        {
            throw new IOException($"{PiecesFile(address)} is no text of a page.");
        }

        var pieces = text.Split(ThenPiece, StringSplitOptions.RemoveEmptyEntries).Select(static piece => piece.Split(NameEnd, 2)).ToDictionary(static piece => piece[0], static piece => piece[1], StringComparer.Ordinal);
        KeepPieces(address, new PagePieces(pieces, sections));
        return KnownPieces[address];
    }

    /// <summary>Cuts the text and the sections out of every one of the published pages and writes them beside it, whole or in pieces as the page has them, and the list of them all.</summary>
    /// <returns>How many pages have a text.</returns>
    internal static int WriteAll(string root, IEnumerable<string> addresses)
    {
        var marks = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var address in addresses)
        {
            var (file, text) = Beside(address, File.ReadAllText(Path.Combine(root, address.TrimStart('/'), "index.html")));
            File.WriteAllText(Path.Combine(root, file), text);
            marks.Add($"{LiveOptions.PathBase}/{file}", Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..12]);
        }

        using var list = File.Create(Path.Combine(root, List));
        using var json = new Utf8JsonWriter(list);
        json.WriteStartObject();
        foreach (var (file, mark) in marks)
        {
            json.WriteString(file, mark);
        }

        json.WriteEndObject();
        return marks.Count;
    }

    // The file beside a page, and what is in it.
    private static (string File, string Text) Beside(string address, string page) =>
        CutPieces(address, page) is { } pieces
            ? (PiecesFile(address), string.Concat(pieces.Pieces.Select(static piece => ThenPiece + piece.Key + NameEnd + piece.Value)) + ThenSections + pieces.Sections)
            : (TextFile(address), Cut(address, page).Text + ThenSections + Cut(address, page).Sections);

    /// <summary>The two parts of a published page.</summary>
    /// <exception cref="InvalidOperationException">It has none, or a part asks for the app: what is fetched later has none of its handlers.</exception>
    internal static PageTextParts Cut(string address, string page) => new(Inside(page, TextId(address)), Inside(page, SectionsId(address)));

    /// <summary>The pieces of a published page by their names, in reading order, and its sections; null where its text is not in pieces.</summary>
    /// <exception cref="InvalidOperationException">A piece asks for the app, stands in another or has a name twice, or the page has no sections.</exception>
    internal static PagePieces? CutPieces(string address, string page)
    {
        var pieces = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in PieceElement().Matches(page).Where(element => string.Equals(element.Groups["address"].Value, address, StringComparison.Ordinal)).Select(static element => element.Groups["name"].Value))
        {
            var piece = Inside(page, PieceId(address, name));
            if (piece.Contains($"id=\"{address}~", StringComparison.Ordinal) || !pieces.TryAdd(name, piece))
            {
                throw new InvalidOperationException($"The piece {name} of {address} is there twice, or has another in it.");
            }
        }

        return pieces.Count == 0 ? null : new PagePieces(pieces, Inside(page, SectionsId(address)));
    }

    // What is in the div with the id: to the </div> that closes it. Written by Rask and Markdig, every div in it is closed.
    private static string Inside(string page, string id)
    {
        var at = page.IndexOf($" id=\"{id}\"", StringComparison.Ordinal);
        var from = at < 0 ? page.Length : page.IndexOf('>', at) + 1;
        var open = 1;
        foreach (Match div in Div().Matches(page, from))
        {
            open += div.Value[1] == '/' ? -1 : 1;
            if (open == 0)
            {
                var inside = page[from..div.Index];
                return inside.Contains("data-rask-on-", StringComparison.Ordinal)
                    ? throw new InvalidOperationException($"#{id} has something in it that only the running app answers.")
                    : inside;
            }
        }

        throw new InvalidOperationException($"There is no #{id} in the page, or it is not closed.");
    }

    private static string TextFile(string address) => address.TrimStart('/') + "/article.html";

    private static string PiecesFile(string address) => address.TrimStart('/') + "/pieces.html";

    [GeneratedRegex(" id=\"(?<address>/[^\"~]*)~(?<name>\\w+)\"", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: Timeout.Infinite)]
    private static partial Regex PieceElement();

    [GeneratedRegex("<div\\b|</div>", RegexOptions.None, matchTimeoutMilliseconds: Timeout.Infinite)]
    private static partial Regex Div();
}
