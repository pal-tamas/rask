using Rask.Shadcn;

namespace Parcels.Docs;

public sealed partial class ProgressDemoExample : Component
{
    private double _done = 13;

    protected override async Task OnMount()
    {
        await Task.Delay(500);
        _done = 66;
    }

    protected override Component? Render() => Ui.Progress.Value(_done).Class("w-[60%]").Aria(("label", "Progress"));
}
