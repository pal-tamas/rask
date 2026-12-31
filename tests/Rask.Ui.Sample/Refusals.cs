namespace Parcels;

/// <summary>What is said while a dialog is open: a save that is refused, and one that goes on.</summary>
[Route("/refusals")]
public sealed partial class Refusals : Component
{
    private bool Open { get; set; }

    private int Saved { get; set; }

    protected override Component? Render() =>
        Main.Class("p-8")[
            Ui.Dialog.Open(Open).OnOpenChange(open => Open = open)[
                Ui.DialogTrigger[Ui.Button["Edit"]],
                Ui.DialogContent[
                    Ui.DialogHeader[Ui.DialogTitle["Edit"], Ui.DialogDescription["What is said while this is open."]],
                    P.Id("saved")[$"Saved {Saved} times"],
                    Ui.DialogFooter[
                        Ui.Button.Outline.OnClick(() => Toast.Error("Another sender has this name.").Action("Save anyway", () => Saved++))["Refused"],
                        Ui.Button.OnClick(() => { Saved++; Toast.Success("Saved"); })["Save"]
                    ],
                    Ui.Dialog[Ui.DialogTrigger["More"], Ui.DialogContent[Ui.DialogTitle["In front"], Ui.Button.OnClick(() => Toast.Info("From the one in front"))["Say"]]]
                ]
            ]
        ];
}
