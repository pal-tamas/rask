using Rask.Core.Live;

namespace Rask.Site.Kit;

public sealed partial class QuestionnaireControlledExample : Component
{
    private static readonly Ui.QuestionnaireItemDefinition[] Items = [new("scope", Required: true), new("checks", Required: true), new("output", Required: true)];

    private string _item = "scope";

    private string Checkpoint => _item switch { "scope" => "Change scope", "checks" => "Verification", _ => "Final output" };

    protected override Component? Render() =>
        Div.Class("relative mx-auto flex h-full w-full max-w-md flex-col")[
            P.Role("status").Class("absolute end-0 top-0 text-sm text-muted-foreground")[$"Current checkpoint: {Checkpoint}"],
            Ui.Questionnaire.Items(Items).Item(_item).OnItemChange(item => _item = item).OnSubmit(Save).Class("mt-auto")[
                Ui.QuestionnaireProgress,
                Ui.QuestionnaireItem.Name("scope").Required()[
                    Ui.QuestionnaireTitle["What may the agent change?"],
                    Ui.QuestionnaireDescription["The host stores the active checkpoint while Questionnaire navigates."],
                    Ui.QuestionnaireChoices[
                        Ui.QuestionnaireChoice.Value("component")["Only the target component"],
                        Ui.QuestionnaireChoice.Value("tests")["Component and related tests"],
                        Ui.QuestionnaireChoice.Value("feature")["The complete feature area"]
                    ],
                    Ui.QuestionnaireError
                ],
                Ui.QuestionnaireItem.Name("checks").Required()[
                    Ui.QuestionnaireTitle["Which verification level should it use?"],
                    Ui.QuestionnaireChoices[
                        Ui.QuestionnaireChoice.Value("targeted")["Targeted tests"],
                        Ui.QuestionnaireChoice.Value("package")["Package tests and typecheck"],
                        Ui.QuestionnaireChoice.Value("full")["Full workspace verification"]
                    ],
                    Ui.QuestionnaireError
                ],
                Ui.QuestionnaireItem.Name("output").Required()[
                    Ui.QuestionnaireTitle["What should the agent return when finished?"],
                    Ui.QuestionnaireChoices[
                        Ui.QuestionnaireChoice.Value("summary")["Concise summary"],
                        Ui.QuestionnaireChoice.Value("diff")["Summary with changed files"],
                        Ui.QuestionnaireChoice.Value("handoff")["Detailed implementation handoff"]
                    ],
                    Ui.QuestionnaireError
                ],
                Ui.QuestionnaireActions[Ui.QuestionnairePrevious, Ui.QuestionnaireNext["Next"], Ui.QuestionnaireSubmit["Save workflow"]]
            ]
        ];

    private static void Save(FormData answers) =>
        Toast.Show($"Scope: {answers.GetValueOrDefault("scope", "None")} · Verification: {answers.GetValueOrDefault("checks", "None")} · Output: {answers.GetValueOrDefault("output", "None")}")
            .Heading("Agent workflow configured");
}
