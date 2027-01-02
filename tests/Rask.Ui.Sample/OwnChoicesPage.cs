namespace Parcels;

/// <summary>Choices the page asks nothing about: the browser keeps them, and a form reads them by their names. The page around them is drawn again meanwhile.</summary>
[Route("/own-choices")]
public sealed partial class OwnChoicesPage : Component
{
    private int _drawn;
    private string _currency = "usd";

    protected override Component? Render() =>
        Main.Class("grid max-w-sm gap-6 p-8")[
            Div.Id("choices").Data("drawn", $"{_drawn}")[
                Ui.Select.Value(_currency).Name("currency")[
                    Ui.SelectTrigger.Class("w-full").Aria(("label", "Currency"))[Ui.SelectValue],
                    Ui.SelectContent[Ui.SelectItem.Value("usd")["Dollar"], Ui.SelectItem.Value("eur")["Euro"], Ui.SelectItem.Value("gbp")["Pound"], Ui.SelectItem.Value("huf").Disabled()["Forint"]]],
                Ui.RadioGroup.Value("a").Id("plan").Aria(("label", "Plan"))[
                    Ui.RadioGroupItem.Value("a").Aria(("label", "Small")), Ui.RadioGroupItem.Value("b").Aria(("label", "Large"))],
                Ui.Checkbox.Checked().Name("news").Aria(("label", "News")),
                Ui.Switch.Name("night").Aria(("label", "Night"))],
            Ui.Button.OnClick(() => _drawn++)["Draw again"],
            Ui.Button.OnClick(() => _currency = "gbp")["Pound for everyone"],
            Output[_drawn]
        ];
}
