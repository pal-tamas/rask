using System.Globalization;
using Rask.Core;
using Rask.Core.Routing;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>A sign-in form in a panel that hears presses itself, and a search that is the browser's own. The browser host draws it too (Rask.Wasm.Fixture.Wasm).</summary>
[Route("/early-form")]
public sealed partial class EarlyFormPage : Component
{
    private readonly EarlySignIn _who = new();
    private int _signIns;
    private int _presses;
    private string _as = "nobody";

    /// <inheritdoc />
    protected override string? HtmlLang => "en";

    /// <inheritdoc />
    protected override Component? Render() => Div[
        Div.Id("panel").OnClick(() => _presses++)[
            Form.Model(_who).OnSubmit(SignIn).Id("sign-in")[
                Input.Bind(() => _who.Name).Id("name"),
                Input.Bind(() => _who.Password).Type(InputType.Password).Id("password"),
                Button.Type(ButtonType.Submit).Id("send")["Sign in"]
            ],
            Button.Type(ButtonType.Button).Id("more").PopoverTarget("extra")["More"],
            Div.Id("extra").Popover(Popover.Auto)["What the browser opens by itself"]
        ],
        P.Id("pressed")[_presses],
        P.Id("said")[$"{_signIns.ToString(CultureInfo.InvariantCulture)} as {_as}"],
        Raw.Value("<form id=\"search\"><input id=\"q\" name=\"q\"><button id=\"find\">Find</button></form>")
    ];

    private void SignIn()
    {
        _signIns++;
        _as = $"{_who.Name} with {_who.Password.Length.ToString(CultureInfo.InvariantCulture)} characters";
    }
}

/// <summary>What the form holds.</summary>
public sealed class EarlySignIn
{
    /// <summary>Who signs in.</summary>
    public string Name { get; set; } = "";

    /// <summary>What must never stand in an address.</summary>
    public string Password { get; set; } = "";
}
