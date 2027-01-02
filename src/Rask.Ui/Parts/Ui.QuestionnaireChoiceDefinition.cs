namespace Rask;

public static partial class Ui
{
    /// <summary>An answer of a question, as the questionnaire is told of it.</summary>
    /// <param name="Value">What is posted with it.</param>
    /// <param name="Disabled">Whether it can't be chosen, and so has no key.</param>
    public sealed record QuestionnaireChoiceDefinition(string Value, bool Disabled = false);
}
