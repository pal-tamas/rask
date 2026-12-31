using Rask.Core.Live;

namespace Rask.Site.Kit;

public sealed partial class QuestionnaireDemoExample : Component
{
    private static readonly Question[] Questions =
    [
        new("direction", "What should the agent build next?", "Choose a direction or describe another task.",
        [
            new("tool-calls", "Tool call timeline", "Show what the agent ran and what came back."),
            new("approvals", "Approval checkpoints", "Ask before sensitive or destructive actions."),
            new("handoffs", "Sub-agent handoffs", "Make delegated work and results easier to follow."),
        ], Required: true, HasOther: true),
        new("signals", "What should every progress update include?", "Select all that apply, or skip this question.",
        [
            new("progress", "Progress"),
            new("decisions", "Decisions"),
            new("risks", "Risks"),
            new("next-step", "Next step"),
        ], Multiple: true),
        new("timing", "When should work begin?", "Choose when the agent should begin the work.",
        [
            new("now", "Start now"),
            new("next-cycle", "Next development cycle"),
            new("backlog", "Add it to the backlog"),
        ], Required: true),
    ];

    private static readonly Ui.QuestionnaireItemDefinition[] Items =
        [.. Questions.Select(static q => new Ui.QuestionnaireItemDefinition(q.Name, q.Required, Choices: [.. q.Answers.Select(static a => new Ui.QuestionnaireChoiceDefinition(a.Value))]))];

    protected override Component? Render() =>
        Ui.Questionnaire.Items(Items).DefaultItem("direction").Shortcuts(Ui.QuestionnaireShortcutMode.Letters).OnSubmit(Save).Class("mx-auto max-w-md")[
            Ui.QuestionnaireProgress,
            Questions.Select(static question =>
                Ui.QuestionnaireItem.Key(question.Name).Name(question.Name).Required(question.Required).Multiple(question.Multiple)[
                    Ui.QuestionnaireTitle[question.Title],
                    Ui.QuestionnaireDescription[question.Description],
                    Ui.QuestionnaireChoices[
                        question.Answers.Select(static answer =>
                            Ui.QuestionnaireChoice.Key(answer.Value).Value(answer.Value)[
                                Span.Class("font-medium")[answer.Label],
                                answer.Description is null ? null : Span.Class("text-muted-foreground")[answer.Description]
                            ]
                        ),
                        question.HasOther ? Ui.QuestionnaireInput.Placeholder("Describe another feature…").Aria(("label", "Another agent feature")) : null
                    ],
                    Ui.QuestionnaireError
                ]
            ),
            Ui.QuestionnaireActions[
                Ui.QuestionnairePrevious,
                Ui.QuestionnaireSkip,
                Ui.QuestionnaireNext["Next"],
                Ui.QuestionnaireSubmit["Save plan"]
            ]
        ];

    private static void Save(FormData answers) =>
        Toast.Show($"Direction: {answers.GetValueOrDefault("direction", "None")} · Progress signals: {string.Join(", ", answers.GetAll("signals").DefaultIfEmpty("None"))} · Timing: {answers.GetValueOrDefault("timing", "None")}")
            .Heading("Agent plan saved");

    private sealed record Question(string Name, string Title, string Description, Answer[] Answers, bool Required = false, bool Multiple = false, bool HasOther = false);

    private sealed record Answer(string Value, string Label, string? Description = null);
}
