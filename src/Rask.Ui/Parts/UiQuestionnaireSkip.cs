namespace Rask;

/// <summary>shadcn's <c>QuestionnaireSkip</c>: the button that goes on without an answer. It is there where the question may be left out.</summary>
public sealed partial class UiQuestionnaireSkip : UiButtonBase
{
    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    private protected override (string Name, string? Value)[] Asks => QuestionnairePrimitive.Button("Skip", QuestionnaireScope.Here.IsOptional, this);
}
