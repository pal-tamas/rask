namespace Parcels.Docs;

public sealed partial class SliderControlledExample : Component
{
    private double[] Temperature { get; set; } = [0.3, 0.7];

    protected override Component? Render() =>
        Div.Class("mx-auto grid w-full max-w-xs gap-3")[
            Div.Class("flex items-center justify-between gap-2")[
                Ui.Label.For("slider-demo-temperature")["Temperature"],
                Span.Class("text-sm text-muted-foreground")[string.Join(", ", Temperature)]
            ],
            Ui.Slider.Bind(() => Temperature).Live().Id("slider-demo-temperature").Min(0).Max(1).Step(0.1)
        ];
}
