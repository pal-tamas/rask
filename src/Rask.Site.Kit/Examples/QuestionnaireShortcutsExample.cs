using Rask.Core.Live;

namespace Rask.Site.Kit;

public sealed partial class QuestionnaireShortcutsExample : Component
{
    private static readonly Ui.QuestionnaireItemDefinition[] Items = [new("action", Required: true, Choices: [new("inspect"), new("tests"), new("patch")])];

    private string Keys { get; set; } = "letters";

    private Ui.QuestionnaireShortcutMode? Shortcuts => Keys switch { "letters" => Ui.QuestionnaireShortcutMode.Letters, "numbers" => Ui.QuestionnaireShortcutMode.Numbers, _ => null };

    protected override Component? Render() =>
        Div.Class("relative mx-auto flex h-full w-full max-w-md flex-col")[
            Ui.NativeSelect.Bind(() => Keys).Class("absolute end-0 top-0").Aria(("label", "Shortcut style"))[
                Ui.NativeSelectOption.Value("none")["No shortcuts"],
                Ui.NativeSelectOption.Value("letters")["Letters"],
                Ui.NativeSelectOption.Value("numbers")["Numbers"]
            ],
            Ui.Questionnaire.Items(Items).Shortcuts(Shortcuts).OnSubmit(Save).Class("mt-auto")[
                Ui.QuestionnaireItem.Name("action").Required()[
                    Ui.QuestionnaireTitle["What should the agent do next?"],
                    Ui.QuestionnaireDescription["Use the displayed shortcut or navigate with the keyboard."],
                    Ui.QuestionnaireChoices[
                        Ui.QuestionnaireChoice.Value("inspect")["Inspect the implementation"],
                        Ui.QuestionnaireChoice.Value("tests")["Run the relevant tests"],
                        Ui.QuestionnaireChoice.Value("patch")["Prepare the patch"]
                    ],
                    Ui.QuestionnaireError
                ],
                Ui.QuestionnaireActions[Ui.QuestionnaireSubmit["Confirm action"]]
            ]
        ];

    private void Save(FormData answers) => Toast.Show($"Action: {answers.GetValueOrDefault("action", "None")} · Shortcuts: {Keys}").Heading("Next action selected");
}
