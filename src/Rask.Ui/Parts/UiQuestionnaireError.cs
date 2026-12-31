namespace Rask;

/// <summary>shadcn's <c>QuestionnaireError</c>: what is asked for, shown once the reader wants to go on without it. <c>Choose an answer to continue.</c> when nothing is written in it.</summary>
public sealed partial class UiQuestionnaireError : UiBlock
{
    private static HTMLParagraphElement Error(HTMLParagraphElement words) =>
        words.Hidden(!QuestionnaireItemScope.Here.Invalid).Data(QuestionnairePrimitive.Mark, QuestionnairePrimitive.Said("Error", ("children", true)));

    private static string Asked => QuestionnaireItemScope.Here.Required
        ? RaskStrings.Get(RaskString.QuestionnaireRequired, "Choose an answer to continue.")
        : RaskStrings.Get(RaskString.QuestionnaireOptional, "Choose an answer or skip this question.");

    private static Component?[] Inside(IEnumerable<Component?> children)
    {
        Component?[] all = [.. children];
        return Array.Exists(all, static child => child is not null) ? all : [Asked];
    }
}
