using Rask.Shadcn;

namespace Parcels.Docs;

public sealed partial class DialogDemoExample : Component
{
    private readonly Profile _profile = new() { Name = "Pedro Duarte", Username = "@peduarte" };

    protected override Component? Render() =>
        Ui.Dialog[
            Ui.DialogTrigger[Ui.Button.Outline["Open Dialog"]],
            Ui.DialogContent.Class("sm:max-w-sm")[
                Ui.DialogHeader[
                    Ui.DialogTitle["Edit profile"],
                    Ui.DialogDescription["Make changes to your profile here. Click save when you're done."]
                ],
                Form.Model(_profile).OnSubmit(_ => Task.CompletedTask)[profile => [
                    Ui.Field.Bind(() => profile.Name),
                    Ui.Field.Bind(() => profile.Username),
                    Ui.DialogFooter[
                        Ui.DialogClose[Ui.Button.Outline["Cancel"]],
                        Ui.Button.Submit["Save changes"]
                    ]
                ]]
            ]
        ];

    private sealed class Profile
    {
        public string Name { get; set; } = "";

        public string Username { get; set; } = "";
    }
}
