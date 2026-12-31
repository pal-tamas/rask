using Rask.Core.Live;

namespace Rask.Site.Kit;

public sealed partial class QuestionnaireProgressExample : Component
{
    private static readonly Ui.QuestionnaireItemDefinition[] Items = [new("scope", Required: true), new("strategy", Required: true), new("tests", Required: true), new("delivery", Required: true)];

    protected override Component? Render() =>
        Ui.Questionnaire.Items(Items).DefaultItem("scope").OnSubmit(Save).Class("mx-auto max-w-md")[
            Ui.QuestionnaireProgress.Class("w-full").Template(static state => (Component)([
                Div.Class("mb-2 flex gap-1.5").Aria("hidden", "true")[
                    Enumerable.Range(0, state.Total).Select(index => Span.Key(index).Class("h-1.5 flex-1 rounded-full", index < state.Current ? "bg-primary" : "bg-muted"))
                ],
                Span[$"Checkpoint {state.Current} of {state.Total}"]
            ])),
            Ask("scope", "How large is the change?", ("small", "Small patch"), ("medium", "Feature-sized change"), ("large", "Cross-package change")),
            Ask("strategy", "How should commits be organized?", ("single", "Single commit"), ("logical", "Logical commits"), ("squash", "Squash before review")),
            Ask("tests", "Which tests should run?", ("targeted", "Targeted tests"), ("package", "Package suite"), ("workspace", "Full workspace")),
            Ask("delivery", "How should the work be delivered?", ("patch", "Patch only"), ("commit", "Committed locally"), ("branch", "Push a review branch")),
            Ui.QuestionnaireActions[Ui.QuestionnairePrevious, Ui.QuestionnaireNext["Next"], Ui.QuestionnaireSubmit["Finish plan"]]
        ];

    private static Component Ask(string name, string title, params (string Value, string Label)[] answers) =>
        Ui.QuestionnaireItem.Name(name).Required()[
            Ui.QuestionnaireTitle[title],
            Ui.QuestionnaireChoices[answers.Select(static answer => Ui.QuestionnaireChoice.Key(answer.Value).Value(answer.Value)[answer.Label])],
            Ui.QuestionnaireError
        ];

    private static void Save(FormData answers) =>
        Toast.Show($"Scope: {answers.GetValueOrDefault("scope", "None")} · Commits: {answers.GetValueOrDefault("strategy", "None")} · Tests: {answers.GetValueOrDefault("tests", "None")} · Delivery: {answers.GetValueOrDefault("delivery", "None")}")
            .Heading("Pull request plan ready");
}
