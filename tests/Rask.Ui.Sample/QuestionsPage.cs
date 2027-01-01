namespace Parcels;

/// <summary>A question before a press, and questions from code.</summary>
[Route("/questions")]
public sealed partial class QuestionsPage : Component
{
    private string _answer = "none";

    protected override Component? Render() =>
        Main.Class("p-8")[
            P.Id("answer")[_answer],
            Ui.Button.Id("press").Destructive.OnClick(() => _answer = "pressed").Confirm("Delete it?", heading: "Delete the parcel")["Delete"],
            Ui.Button.Id("ask").OnClick(async () => _answer = await Confirm.Ask("Tell the driver?") ? "yes" : "no")["Ask"],
            Ui.Button.Id("own").OnClick(async () =>
            {
                await Confirm.Heading("Kilometres").No("Nem").Yes("Igen").Primary().Require("Is it 120 000?");
                _answer = "required";
            })["Ask in its own words"],
            Ui.Button.Id("typed").Destructive.OnClick(() => _answer = "typed").Confirm("Type oak to delete it.", expect: "oak")["Delete oak"]
        ];
}

/// <summary>The same in an app that draws the dialog itself: its own is the one that asks.</summary>
[Route("/questions/own")]
public sealed partial class OwnQuestionPage : Component
{
    protected override Component? Render() => [QuestionsPage, ConfirmQuestion];
}
