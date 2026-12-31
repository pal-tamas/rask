namespace Rask;

/// <summary>The step of a questionnaire's progress that takes what the page draws.</summary>
public static class UiQuestionnaireSteps
{
    /// <summary>What is drawn in it, given where the questionnaire stands: <c>.Template(state =&gt; $"{state.Current} / {state.Total}")</c>.</summary>
    public static UiQuestionnaireProgress Template(this UiQuestionnaireProgress progress, Func<Ui.QuestionnaireProgressState, Component?> drawn) => progress.Template(new Ui.QuestionnaireProgressTemplate(drawn));
}
