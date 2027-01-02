using System.Globalization;
using Rask.Core;
using Rask.Core.Live;
using Rask.Core.Routing;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>A form whose choices nobody listens to: the browser keeps them, and the handler reads them by their names. The browser host draws it too (Rask.Wasm.Fixture.Wasm).</summary>
[Route("/early-choice")]
public sealed partial class EarlyChoicePage : Component
{
    private readonly EarlyOrder _order = new();
    private int _sent;
    private string _what = "nothing";

    /// <inheritdoc />
    protected override string? HtmlLang => "en";

    /// <inheritdoc />
    protected override Component? Render() => Div[
        Form.Model(_order).OnAnySubmit(Take).Id("order")[
            Ui.Select.Value("usd").Name("currency").Id("currency")[
                Ui.SelectTrigger.Aria(("label", "Currency"))[Ui.SelectValue],
                Ui.SelectContent[Ui.SelectItem.Value("usd")["Dollar"], Ui.SelectItem.Value("eur")["Euro"]]],
            Ui.RadioGroup.Value("a").Id("plan").Aria(("label", "Plan"))[
                Ui.RadioGroupItem.Value("a").Aria(("label", "Small")), Ui.RadioGroupItem.Value("b").Aria(("label", "Large"))],
            Button.Type(ButtonType.Submit).Id("send")["Send"]
        ],
        P.Id("said")[$"{_sent.ToString(CultureInfo.InvariantCulture)} {_what}"]
    ];

    private void Take(FormData form)
    {
        _sent++;
        _what = $"{form["currency"]} {form["plan"]}";
    }
}

/// <summary>What the form is of; the choices are not bound to it.</summary>
public sealed class EarlyOrder;
