namespace Rask;

/// <summary>shadcn's <c>QuestionnaireNext</c>: the button that goes on to the next question, once this one is answered. On the last one <c>QuestionnaireSubmit</c> stands in its place.</summary>
public sealed partial class UiQuestionnaireNext : UiButtonBase
{
    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    private protected override (string Name, string? Value)[] Asks => QuestionnairePrimitive.Button("Next", QuestionnaireScope.Here.State is { Total: > 1, Last: false }, this);
}
