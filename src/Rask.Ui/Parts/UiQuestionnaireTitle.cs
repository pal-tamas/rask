namespace Rask;

/// <summary>shadcn's <c>QuestionnaireTitle</c>: the question itself. A part written in it alone, <c>Ui.CardTitle</c> for example, is the title.</summary>
public sealed partial class UiQuestionnaireTitle : UiBlock
{
    private Element Title(Element written, string slot, string look) => Opener(QuestionnairePrimitive.Worded(Children, written, Markup.Legend), slot, look, null, [("data-" + QuestionnairePrimitive.Mark, "Title")]);
}
