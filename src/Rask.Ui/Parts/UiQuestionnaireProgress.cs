using System.Text.Json;

namespace Rask;

/// <summary>shadcn's <c>QuestionnaireProgress</c>: which question it is, and of how many. <c>.Template(state =&gt; …)</c> draws it another way.</summary>
public sealed partial class UiQuestionnaireProgress : UiBlock
{
    private Ui.QuestionnaireProgressState? _told;

    /// <summary>What is drawn in it, given where the questionnaire stands.</summary>
    public Func<Ui.QuestionnaireProgressState, Component?>? Template { get; set; }

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    private Ui.QuestionnaireProgressState State => _told ?? QuestionnaireScope.Here.State;

    private static string Words => RaskStrings.Get(RaskString.QuestionnaireProgress, "Question {0} of {1}");

    private string? Line => State is { Total: > 0 } state ? RaskStrings.Get(RaskString.QuestionnaireProgress, "Question {0} of {1}", state.Current, state.Total) : null;

    private HTMLDivElement Progress(HTMLDivElement box) => box
        .Data(Pairs.Of((QuestionnairePrimitive.Mark, QuestionnairePrimitive.Said("Progress", ("children", Template is null ? null : true))), ("rask-questionnaire-words", Words)))
        .Aria(Pairs.Of(("label", RaskStrings.Get(RaskString.QuestionnaireProgressName, "Questionnaire progress")), ("live", "polite"),
            Pairs.When(Line is not null, "valuemin", "1"), Pairs.When(Line is not null, "valuemax", State.Total.ToString(CultureInfo.InvariantCulture)),
            Pairs.When(Line is not null, "valuenow", State.Current.ToString(CultureInfo.InvariantCulture)), Pairs.When(Line is not null, "valuetext", Line)));

    private IEnumerable<Component?> Inside(IEnumerable<Component?> children) =>
        Template is null ? [Line, .. children] : [Template(State), Kit.Hears("rask-questionnaire-state", Hear)];

    // {"current":2,"first":false,"last":false,"total":3}, if that is what a browser sends.
    private ValueTask Hear(string said)
    {
        try
        {
            if (JsonDocument.Parse(said).RootElement is { ValueKind: JsonValueKind.Object } state)
            {
                _told = new(state.GetProperty("current").GetInt32(), state.GetProperty("total").GetInt32(), state.GetProperty("first").GetBoolean(), state.GetProperty("last").GetBoolean());
                StateHasChanged();
            }
        }
        catch (Exception why) when (why is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            // Nothing a questionnaire says.
        }

        return ValueTask.CompletedTask;
    }
}
