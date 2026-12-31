namespace Rask;

public static partial class Ui
{
    /// <summary>Where a questionnaire stands.</summary>
    /// <param name="Current">Which question is shown, the first being 1; 0 while there is none.</param>
    /// <param name="Total">How many there are.</param>
    /// <param name="First">Whether it is the first.</param>
    /// <param name="Last">Whether it is the last.</param>
    public sealed record QuestionnaireProgressState(int Current, int Total, bool First, bool Last);

    /// <summary>What the page draws in a questionnaire's progress.</summary>
    public sealed class QuestionnaireProgressTemplate
    {
        internal QuestionnaireProgressTemplate(Func<QuestionnaireProgressState, Component?> draw) => Draw = draw;

        internal Func<QuestionnaireProgressState, Component?> Draw { get; }
    }
}
