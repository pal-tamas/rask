namespace Parcels.Docs;

public sealed partial class FieldSliderExample : Component
{
    private int[] Price { get; set; } = [200, 800];

    protected override Component? Render() =>
        Ui.Field.Class("w-full max-w-xs")[
            Ui.FieldLabel["Price Range"],
            Ui.FieldDescription[
                "Set your budget range ($", Span.Class("font-medium tabular-nums")[Price[0]], " - ", Span.Class("font-medium tabular-nums")[Price[1]], ")."
            ],
            Ui.Slider.Bind(() => Price).Live().Max(1000).Step(10).Class("mt-2 w-full")
        ];
}
