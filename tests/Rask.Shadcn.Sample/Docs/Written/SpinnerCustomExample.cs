using Rask.Shadcn;

namespace Parcels.Docs;

public sealed partial class SpinnerCustomExample : Component
{
    protected override Component? Render() =>
        Div.Class("flex items-center gap-4")[
            Lucide.Loader.Class("size-4 animate-spin").Role("status").Aria(("label", "Loading"), ("hidden", "false"))
        ];
}
