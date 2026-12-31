namespace Rask;

public static partial class Ui
{
    /// <summary>The keys that choose an answer: shadcn's <c>shortcuts</c>.</summary>
    public enum QuestionnaireShortcutMode
    {
        /// <summary>A, B, C …, for up to 26 answers.</summary>
        Letters,

        /// <summary>1, 2, 3 …, for up to nine.</summary>
        Numbers,
    }
}
