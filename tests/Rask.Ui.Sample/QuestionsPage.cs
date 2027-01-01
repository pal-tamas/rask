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

/// <summary>A form that asks before it is left, and a toast.</summary>
[Route("/questions/leave")]
public sealed partial class LeavePage : Component
{
    private readonly Note _note = new();

    protected override Component? Render() =>
        Main.Class("p-8")[
            Form.Model(_note).OnSubmit(_ => { })[Ui.Input.Bind(() => _note.Text).Id("text"), Ui.Button.Submit["Save"]],
            Ui.Button.Id("say").OnClick(() => Toast.Success("Said once"))["Say"],
            Ui.Button.Link.Id("away").Href(Routes.HomePage())["Away"]
        ];

    private sealed class Note
    {
        public string Text { get; set; } = "";
    }
}
