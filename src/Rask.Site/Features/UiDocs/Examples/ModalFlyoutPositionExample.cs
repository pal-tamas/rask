namespace Rask.Site.Features.UiDocs.Examples;

public sealed partial class ModalFlyoutPositionExample : Component
{
    protected override Component? Render() =>
        Div.Class("flex flex-wrap gap-2")[
            Ui.DialogTrigger.Name("flyout-left")[Ui.Button["From the left"]],
            Ui.DialogTrigger.Name("flyout-bottom")[Ui.Button["From the bottom"]],
            Ui.Dialog.Name("flyout-left").Flyout().Left[
                Div.Class("space-y-6")[Ui.Heading.Level(2).Lg["Navigation"], Ui.Text["A flyout from the left edge."]]
            ],
            Ui.Dialog.Name("flyout-bottom").Flyout().Bottom[
                Div.Class("space-y-6")[Ui.Heading.Level(2).Lg["Share"], Ui.Text["A flyout from the bottom edge."]]
            ]
        ];
}
