using Rask.Core.Live;

namespace Rask.Site.Kit;

public sealed partial class QuestionnaireNavigationStateExample : Component
{
    private static readonly Ui.QuestionnaireItemDefinition[] Items = [new("permission", Required: true), new("verification", Required: true)];

    private readonly Dictionary<string, Ui.QuestionnaireItemStatus> _statuses = [];
    private string _item = "permission";

    protected override Component? Render()
    {
        var unanswered = _statuses.GetValueOrDefault(_item) == Ui.QuestionnaireItemStatus.Unanswered;

        return Ui.Questionnaire.Items(Items).Item(_item).OnItemChange(item => _item = item).OnSubmit(Save).Class("mx-auto max-w-md")[
            Ui.QuestionnaireProgress,
            Ui.QuestionnaireItem.Name("permission").Required().OnStatusChange(status => _statuses["permission"] = status)[
                Ui.QuestionnaireTitle["What may the agent modify?"],
                Ui.QuestionnaireDescription["Next is intentionally disabled until an answer is selected."],
                Ui.QuestionnaireChoices[
                    Ui.QuestionnaireChoice.Value("files")["Project files"],
                    Ui.QuestionnaireChoice.Value("tests")["Project files and tests"],
                    Ui.QuestionnaireChoice.Value("config")["Files, tests, and configuration"]
                ],
                Ui.QuestionnaireError
            ],
            Ui.QuestionnaireItem.Name("verification").Required().OnStatusChange(status => _statuses["verification"] = status)[
                Ui.QuestionnaireTitle["What must pass before completion?"],
                Ui.QuestionnaireChoices[
                    Ui.QuestionnaireChoice.Value("tests")["Tests"],
                    Ui.QuestionnaireChoice.Value("types")["Tests and types"],
                    Ui.QuestionnaireChoice.Value("all")["Tests, types, and visual QA"]
                ],
                Ui.QuestionnaireError
            ],
            Ui.QuestionnaireActions[
                Ui.QuestionnairePrevious,
                Ui.QuestionnaireNext.Secondary.Disabled(unanswered).Class("data-[status=unanswered]:opacity-50")["Next"],
                Ui.QuestionnaireSubmit.Disabled(unanswered)["Save permissions"]
            ]
        ];
    }

    private static void Save(FormData answers) =>
        Toast.Show($"Permission: {answers.GetValueOrDefault("permission", "None")} · Verification: {answers.GetValueOrDefault("verification", "None")}").Heading("Permissions saved");
}
