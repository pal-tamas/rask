using Rask.Shadcn;

namespace Parcels.Docs;

public sealed partial class InputGroupCustomExample : Component
{
    protected override Component? Render() =>
        Div.Class("grid w-full max-w-sm gap-6")[
            Ui.InputGroup[
                Textarea.Of<string>().Data("slot", "input-group-control").Placeholder("Autoresize textarea...")
                    .Class("flex field-sizing-content min-h-16 w-full resize-none rounded-md bg-transparent px-3 py-2.5 text-base transition-[color,box-shadow] outline-none md:text-sm"),
                Ui.InputGroupAddon.BlockEnd[Ui.InputGroupButton.Sm.Variant(Ui.ButtonVariant.Outline).Class("ml-auto")["Submit"]]
            ]
        ];
}
