namespace Rask;

/// <summary>What the parts of a questionnaire need of it to be drawn as the browser will draw them: the questions, if the page told them, and which one is shown.</summary>
internal sealed record QuestionnaireScope(IReadOnlyList<Ui.QuestionnaireItemDefinition>? Items, string? Now, Ui.QuestionnaireShortcutMode? Shortcuts)
{
    private readonly Ui.QuestionnaireItemDefinition[] _asked = [.. (Items ?? []).Where(static item => !item.Disabled)];

    internal static QuestionnaireScope Here => Context.Get<QuestionnaireScope>() ?? new(null, null, null);

    private int At => Array.FindIndex(_asked, item => string.Equals(item.Name, Now, StringComparison.Ordinal));

    internal Ui.QuestionnaireProgressState State => new(At + 1, _asked.Length, At == 0, At >= 0 && At == _asked.Length - 1);

    /// <summary>Whether the question shown may be skipped.</summary>
    internal bool IsOptional => At >= 0 && !_asked[At].Required;

    internal bool IsShown(string name) => At >= 0 && string.Equals(name, Now, StringComparison.Ordinal);

    /// <summary>The key of an answer: they are given in order, to those that can be chosen.</summary>
    internal string? Key(string question, string answer)
    {
        var answers = Array.Find(_asked, item => string.Equals(item.Name, question, StringComparison.Ordinal))?.Choices.Where(static choice => !choice.Disabled).ToList() ?? [];
        var at = answers.FindIndex(choice => string.Equals(choice.Value, answer, StringComparison.Ordinal));
        return (Shortcuts, at) switch
        {
            (null, _) or (_, < 0) => null,
            (Ui.QuestionnaireShortcutMode.Letters, < 26) => ((char)('A' + at)).ToString(),
            (Ui.QuestionnaireShortcutMode.Numbers, < 9) => (at + 1).ToString(CultureInfo.InvariantCulture),
            _ => null,
        };
    }

    internal static string? Word(Ui.QuestionnaireShortcutMode? keys) => keys switch { Ui.QuestionnaireShortcutMode.Letters => "letters", Ui.QuestionnaireShortcutMode.Numbers => "numbers", _ => null };
}
