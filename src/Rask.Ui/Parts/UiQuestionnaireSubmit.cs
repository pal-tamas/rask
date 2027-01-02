namespace Rask;

/// <summary>shadcn's <c>QuestionnaireSubmit</c>: the button that sends the answers. It is there on the last question.</summary>
public sealed partial class UiQuestionnaireSubmit : UiButtonBase
{
    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    private protected override Ui.ButtonType? Does => Type ?? Ui.ButtonType.Submit;

    private protected override (string Name, string? Value)[] Asks => QuestionnairePrimitive.Button("Submit", QuestionnaireScope.Here.State.Last, this);
}
