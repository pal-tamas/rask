namespace Rask.Site.Features.UiDocs.Examples;

public sealed partial class ModalFloatingExample : Component
{
    protected override Component? Render() =>
        Div[
            Ui.DialogTrigger.Name("edit-profile-floating")[Ui.Button["Edit profile"]],
            Ui.Dialog.Name("edit-profile-floating").Flyout().Floating.Class("md:w-lg")[
                Div.Class("space-y-6")[
                    Ui.Heading.Level(2).Lg["Update profile"],
                    Ui.Subheading["Make changes to your personal details."],
                    Ui.Input.Of<string>().Label("Name").Placeholder("Your name"),
                    Ui.Input.Of<string>().Label("Date of birth").Type(InputType.Date),
                    Div.Class("flex items-center justify-end gap-2")[
                        Ui.DialogClose[Ui.Button.Filled["Cancel"]],
                        Ui.Button.Primary["Save changes"]
                    ]
                ]
            ]
        ];
}
