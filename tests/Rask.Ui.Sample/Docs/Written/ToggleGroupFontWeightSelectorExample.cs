namespace Parcels.Docs;

public sealed partial class ToggleGroupFontWeightSelectorExample : Component
{
    private string FontWeight { get; set; } = "normal";

    protected override Component? Render() =>
        Ui.Field[
            Ui.FieldLabel["Font Weight"],
            Ui.ToggleGroup.Bind(() => FontWeight).Outline.Spacing(2).Lg[
                new[] { "light", "normal", "medium", "bold" }.Select(weight =>
                    Ui.ToggleGroupItem.Key(weight).Value(weight).Class("flex size-16 flex-col items-center justify-center rounded-xl").Aria(("label", weight))[
                        Span.Class("text-2xl leading-none").Style("font-weight:" + (weight switch { "light" => 300, "medium" => 500, "bold" => 700, _ => 400 }))["Aa"],
                        Span.Class("text-xs text-muted-foreground capitalize")[weight]
                    ])
            ],
            Ui.FieldDescription[
                "Use ", Code.Class("rounded-md bg-muted px-1 py-0.5 font-mono")["font-" + FontWeight], " to set the font weight."
            ]
        ];
}
