namespace Rask;

/// <summary>shadcn's <c>QuestionnaireDescription</c>: a sentence under the question. A part written in it alone, <c>Ui.CardDescription</c> for example, is the description.</summary>
public sealed partial class UiQuestionnaireDescription : UiBlock
{
    private Element Description(Element written, string slot, string look) => Opener(QuestionnairePrimitive.Worded(Children, written, Markup.P), slot, look, null, [("data-" + QuestionnairePrimitive.Mark, "Description")]);
}
