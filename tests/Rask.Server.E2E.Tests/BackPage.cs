using Rask.Core;
using Rask.Core.Routing;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     Lists a reader scrolls in, leaves and comes back to. What stands above the rows is one line high or ten, the rows are there at once or a moment
///     later. Drawn by the server and, linked into the fixture, by the browser: <c>BackJourneys</c> walks both.
/// </summary>
[Route("/back/{Kind}")]
public sealed partial class BackPage : Component
{
    public const int RowHeight = 30;

    public static readonly TimeSpan Late = TimeSpan.FromMilliseconds(600);

    public required string Kind { get; set; }

    [QueryParam] public string? Filter { get; set; }

    private int _rows;
    private int _asked;

    // One component for every kind: its parameter changes, and its rows with it.
    protected override async Task OnUpdated()
    {
        if (Kind == "late")
        {
            _rows = 0;
            StateHasChanged();
            await Task.Delay(Late, CancellationToken);
        }

        _rows = Kind switch { "short" => 3, "held" => 0, _ => 400 };
        if (Kind == "filtered")
        {
            Filter = "all"; // the page moves its own address as it opens
        }
    }

    protected override Component? Render() =>
        Main.Style("margin:0;line-height:20px")[
            Nav.Style("position:fixed;top:0;right:0;z-index:1")[
                new[] { "plain", "tall", "late", "short", "filtered" }.Select(static kind => NavLink.Key(kind).Id("to-" + kind).Href("/back/" + kind)[kind + " "]),
                A.Id("to-section").Href("#row-100")["section"],
                // A page that shows itself first and has its rows when Rows is pressed, and a link to one of them.
                NavLink.Id("to-held-section").Href("/back/held#row-100")["a section that comes later "],
                NavLink.Id("to-no-section").Href("/back/held#row-none")["a section that never comes "],
                Button.Id("rows-come").OnClick(() => (_rows, _asked) = (400, _asked + 1)).Data("asked", _asked.ToString(System.Globalization.CultureInfo.InvariantCulture))["Rows"],
                Input.Of<string>().Id("field").Aria("label", "Field")],
            // One element for every kind: what changes its height under the reader is this.
            P.Id("lead").Style($"margin:0;height:{(Kind == "tall" ? 200 : 20)}px")[Kind],
            Ul.Id("rows").Data("kind", Kind).Data("count", _rows.ToString(System.Globalization.CultureInfo.InvariantCulture)).Style("margin:0;padding:0;list-style:none")[
                Enumerable.Range(1, _rows).Select(static n => Li.Key(n).Id($"row-{n}").Style($"height:{RowHeight}px")[$"Row {n}"])]
        ];
}
