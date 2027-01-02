namespace Rask;

/// <summary>What the parts of a question need of it.</summary>
internal sealed record QuestionnaireItemScope(string Name, bool Required, bool Multiple, bool Disabled, bool Invalid)
{
    internal static QuestionnaireItemScope Here => Context.Get<QuestionnaireItemScope>() ?? new("", false, false, false, false);
}
