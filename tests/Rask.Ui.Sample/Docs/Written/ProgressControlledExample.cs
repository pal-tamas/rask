namespace Parcels.Docs;

public sealed partial class ProgressControlledExample : Component
{
    private int Progress { get; set; } = 50;

    protected override Component? Render() =>
        Div.Class("flex w-full max-w-sm flex-col gap-4")[
            Ui.Progress.Value(Progress).Class("w-full"),
            Ui.Slider.Bind(() => Progress).Live()
        ];
}
