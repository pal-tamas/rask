using System.Globalization;
using Rask.Core;
using Rask.Core.Routing;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A button under rows a test adds while the button is down, which it can also have taken away or disabled then.
///     Linked into the WebAssembly fixture too.
/// </summary>
[Route("/pressed")]
public sealed partial class PressedPage : Component
{
    private int _rows;
    private int _presses;
    private int _added;
    private string _shows = "button";

    /// <inheritdoc />
    protected override string? HtmlLang => "en";

    /// <inheritdoc />
    protected override Component? Render() => Div[
        P.Id("presses")[$"presses={_presses.ToString(CultureInfo.InvariantCulture)}"],
        P.Id("rows")[$"rows={_rows.ToString(CultureInfo.InvariantCulture)}"],
        Button.Type(ButtonType.Button).Id("row").OnClick(() => _rows++)["add a row"],
        Button.Type(ButtonType.Button).Id("take").OnClick(() => _shows = "nothing")["take it away"],
        Button.Type(ButtonType.Button).Id("disable").OnClick(() => _shows = "disabled")["disable it"],
        Enumerable.Range(0, _rows).Select(row => Div.Key($"row-{row}").Style("height:60px")[$"row {row}"]),
        _shows == "nothing"
            ? null
            : Button.Key("press").Type(ButtonType.Button).Id("press").Disabled(_shows == "disabled").Style("display:block;width:200px;height:40px")
                .OnClick(() => _presses++)["press"],
        Div.Id("heard").OnPointerDown(() => _added++).Style("width:200px;height:40px")[
            Button.Type(ButtonType.Button).Id("own").OnClick(() => _presses++)[$"heard={_added.ToString(CultureInfo.InvariantCulture)}"]
        ]
    ];
}
