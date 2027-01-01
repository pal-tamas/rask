using Rask.Core;
using Rask.Core.Routing;

namespace Rask.Wasm.Fixture.Wasm;

/// <summary>
///     A page whose text the publish has written and the app does not carry: it says only where the text stands, and leaves what is there. A move to another page
///     fetches that one's. What stands between the texts is the app's, and live.
/// </summary>
[Route("/article/{name}")]
public sealed partial class ArticlePage : Component
{
    public string Name { get; set; } = "";

    protected override Component? Render() => Main[
        H1[Name],
        Nav[A.Id("to-tea").Href(Routes.ArticlePage("tea"))["Tea"], A.Id("to-coffee").Href(Routes.ArticlePage("coffee"))["Coffee"]],
        ArticleText.Key(Name).Name(Name)];
}

/// <summary>The text of one article, in pieces, with what is live between them.</summary>
public sealed partial class ArticleText : Component
{
    // The page the app starts on has its text already; every other comes by a fetch.
    private static bool s_isPublished = true;

    private bool _isPublished;
    private string[]? _pieces;
    private int _cups;

    public required string Name { get; set; }

    protected override async Task OnMount()
    {
        (_isPublished, s_isPublished) = (s_isPublished, false);
        if (!_isPublished)
        {
            await Task.Delay(50);
            _pieces = [$"<p>About {Name}, fetched.</p>", $"<p>More about {Name}, fetched.</p>"];
        }
    }

    protected override Component? Render() => Section[
        Piece(0),
        Button.Id("cups").Type(ButtonType.Button).OnClick(() => _cups++)[$"{_cups} cups"],
        Piece(1)];

    // While it is on its way another element stands there: what is opaque is left as it is, empty too.
    private Component Piece(int at) => _isPublished ? Text(at)
        : _pieces is null ? P.Key("waiting-" + at).Aria("busy", "true")["…"]
        : Text(at)[Raw.Value(_pieces[at])];

    private HTMLDivElement Text(int at) => Div.Key($"{Name}-{at}").Class("text").Data("rask-opaque", "");
}
