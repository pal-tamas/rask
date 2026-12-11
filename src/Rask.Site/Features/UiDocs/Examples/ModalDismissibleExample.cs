namespace Rask.Site.Features.UiDocs.Examples;

public sealed partial class ModalDismissibleExample : Component
{
    protected override Component? Render() =>
        Div[
            Ui.DialogTrigger.Name("demo-filters")[Ui.Button["Filters"]],
            Ui.Dialog.Name("demo-filters").Flyout().Dismissible(false)[
                Div.Class("space-y-6")[
                    Ui.Heading.Level(2).Lg["Filters"],
                    Ui.Text["Only the close button, Escape, or Apply closes this one."],
                    Div.Class("flex")[Ui.Spacer, Ui.DialogClose[Ui.Button.Primary["Apply"]]]
                ]
            ]
        ];
}
