namespace Rask;

/// <summary>shadcn's <c>QuestionnairePrevious</c>: the button that goes back to the question before. It is there once there is one.</summary>
public sealed partial class UiQuestionnairePrevious : UiButtonBase
{
    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    private protected override (string Name, string? Value)[] Asks => QuestionnairePrimitive.Button("Previous", QuestionnaireScope.Here.State is { Current: > 1 }, this);
}
