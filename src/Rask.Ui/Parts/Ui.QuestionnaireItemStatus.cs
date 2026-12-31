namespace Rask;

public static partial class Ui
{
    /// <summary>What became of a question.</summary>
    public enum QuestionnaireItemStatus
    {
        /// <summary>Nothing yet.</summary>
        Unanswered,

        /// <summary>It has an answer.</summary>
        Answered,

        /// <summary>It was left out on purpose.</summary>
        Skipped,
    }
}
