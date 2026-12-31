namespace Rask;

/// <summary>shadcn's <c>QuestionnaireChoice</c>: one answer, the browser's own radio, or its checkbox where a question takes several.</summary>
public sealed partial class UiQuestionnaireChoice : UiBlock
{
    /// <summary>What is posted with it.</summary>
    public string? Value { get; set; }

    /// <summary>Whether it is chosen at first, as in answers saved before.</summary>
    public bool? DefaultChecked { get; set; }

    /// <summary>Whether it is chosen, kept by the page: with <c>OnChange</c>.</summary>
    public bool? Checked { get; set; }

    /// <summary>Whether it can't be chosen.</summary>
    public bool? Disabled { get; set; }

    /// <summary>Runs when the reader chooses it, or takes it back where several can be chosen.</summary>
    public Callback OnChange { get; set; }

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    private static string Type => QuestionnaireItemScope.Here.Multiple ? "checkbox" : "radio";

    private bool IsChosen => Checked ?? DefaultChecked == true;

    private string? Shortcut => QuestionnaireScope.Here.Key(QuestionnaireItemScope.Here.Name, Value ?? "");

    private HTMLLabelElement Choice(HTMLLabelElement label) => label.Data(Pairs.Of(
        (QuestionnairePrimitive.Mark, QuestionnairePrimitive.Said("Choice", ("value", Value ?? ""), ("defaultChecked", DefaultChecked == true ? true : null), ("disabled", Disabled == true ? true : null), ("held", Checked is null ? null : true))),
        ("type", Type), (IsChosen ? "checked" : "unchecked", ""), Pairs.When(Shortcut is not null, "shortcut", Shortcut)));

    private HTMLInputElement<string> ChoiceInput()
    {
        var item = QuestionnaireItemScope.Here;
        var input = Markup.Input.Value(Value ?? "").Type(item.Multiple ? InputType.Checkbox : InputType.Radio).Name(item.Name).Checked(IsChosen).Disabled(item.Disabled || Disabled == true)
            .Data(QuestionnairePrimitive.Mark, "ChoiceInput");
        return OnChange.HasValue ? input.OnChange(new Callback<string>(_ => OnChange.Invoke())) : input;
    }

    private HTMLSpanElement ChoiceShortcut(HTMLSpanElement key) => key.Hidden(Shortcut is null).Aria("hidden", "true").Data(QuestionnairePrimitive.Mark, "ChoiceShortcut");

    private string? InChoiceShortcut() => Shortcut;
}
