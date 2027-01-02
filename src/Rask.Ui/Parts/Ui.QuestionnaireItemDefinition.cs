namespace Rask;

public static partial class Ui
{
    /// <summary>A question, as the questionnaire is told of it before it is drawn.</summary>
    /// <param name="Name">What its answer is posted under: the item's own <c>Name</c>.</param>
    /// <param name="Required">Whether it can't be skipped, as the item says too.</param>
    /// <param name="Disabled">Whether it is left out for now, as the item says too.</param>
    /// <param name="Choices">Its answers in their order, where they are given keys.</param>
    public sealed record QuestionnaireItemDefinition(string Name, bool Required = false, bool Disabled = false, params IReadOnlyList<QuestionnaireChoiceDefinition> Choices);
}
