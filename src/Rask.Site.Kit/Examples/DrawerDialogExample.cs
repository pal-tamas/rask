namespace Rask.Site.Kit;

public sealed partial class DrawerDialogExample : Component
{
    private readonly Answers _answers = new();

    protected override Component? Render() =>
        Div[
            Ui.Dialog[
                Ui.DialogTrigger[Ui.Button.Outline.Class("hidden md:inline-flex")["Edit Profile"]],
                Ui.DialogContent.Class("sm:max-w-[425px]")[
                    Ui.DialogHeader[
                        Ui.DialogTitle["Edit profile"],
                        Ui.DialogDescription["Make changes to your profile here. Click save when you're done."]
                    ],
                    ProfileForm("dialog")
                ]
            ],
            Ui.Drawer[
                Ui.DrawerTrigger[Ui.Button.Outline.Class("md:hidden")["Edit Profile"]],
                Ui.DrawerContent[
                    Ui.DrawerHeader.Class("text-left")[
                        Ui.DrawerTitle["Edit profile"],
                        Ui.DrawerDescription["Make changes to your profile here. Click save when you're done."]
                    ],
                    Div.Class("p-4")[ProfileForm("drawer")]
                ]
            ]
        ];

    private Component ProfileForm(string within) =>
        Form.Model(_answers).OnSubmit(_ => { }).Class("grid items-start gap-6")[
            Div.Class("grid gap-3")[
                Ui.Label.For($"{within}-email")["Email"],
                Ui.Input.Bind(() => _answers.Email).Type(InputType.Email).Id($"{within}-email")
            ],
            Div.Class("grid gap-3")[
                Ui.Label.For($"{within}-username")["Username"],
                Ui.Input.Bind(() => _answers.Username).Id($"{within}-username")
            ],
            Ui.Button.Submit["Save changes"]
        ];

    private sealed class Answers
    {
        public string Email { get; set; } = "shadcn@example.com";

        public string Username { get; set; } = "@shadcn";
    }
}
