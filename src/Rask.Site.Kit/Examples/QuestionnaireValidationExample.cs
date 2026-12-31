using Rask.Core.Live;

namespace Rask.Site.Kit;

public sealed partial class QuestionnaireValidationExample : Component
{
    private static readonly Ui.QuestionnaireItemDefinition[] Items = [new("detail", Required: true), new("audience", Required: true)];

    private string _item = "detail";
    private string? _refused;

    protected override Component? Render() =>
        Ui.Questionnaire.Items(Items).Item(_item).OnItemChange(item => _item = item).OnSubmit(Check).Class("mx-auto max-w-md")[
            Ui.Card.Class("w-full")[
                Ui.QuestionnaireItem.Name("detail").Required().Invalid(_refused is not null)[
                    Ui.CardHeader[
                        Ui.QuestionnaireTitle["How much detail should the answer include?"],
                        Ui.QuestionnaireDescription["Choose the response depth."],
                        Ui.CardAction[Progress()]
                    ],
                    Ui.CardContent[
                        Ui.QuestionnaireChoices[
                            Ui.QuestionnaireChoice.Value("summary").OnChange(() => _refused = null)["Concise summary"],
                            Ui.QuestionnaireChoice.Value("complete").OnChange(() => _refused = null)["Complete answer"]
                        ],
                        Ui.QuestionnaireError[_refused]
                    ]
                ],
                Ui.QuestionnaireItem.Name("audience").Required()[
                    Ui.CardHeader[
                        Ui.QuestionnaireTitle["Who will read the answer?"],
                        Ui.QuestionnaireDescription["Public answers require complete context."],
                        Ui.CardAction[Progress()]
                    ],
                    Ui.CardContent[
                        Ui.QuestionnaireChoices[
                            Ui.QuestionnaireChoice.Value("team")["My team"],
                            Ui.QuestionnaireChoice.Value("public")["Public audience"]
                        ],
                        Ui.QuestionnaireError
                    ]
                ],
                Ui.CardFooter[
                    Ui.QuestionnaireActions[Ui.QuestionnairePrevious, Ui.QuestionnaireNext["Next"], Ui.QuestionnaireSubmit["Validate answers"]]
                ]
            ]
        ];

    private static UiQuestionnaireProgress Progress() => Ui.QuestionnaireProgress.Class("min-w-0").Template(static state => $"{state.Current} / {state.Total}");

    // A rule over two answers: the page takes the reader back to the one that is wrong.
    private void Check(FormData answers)
    {
        if (answers.Get("audience") == "public" && answers.Get("detail") == "summary")
        {
            _refused = "Public answers need enough context. Choose a complete answer.";
            _item = "detail";
            return;
        }

        _refused = null;
        Toast.Show($"Detail: {answers.Get("detail")} · Audience: {answers.Get("audience")}").Heading("Agent response configured");
    }
}
