namespace Rask;

/// <summary>shadcn's <c>QuestionnaireInput</c>: an answer in the reader's own words. It is the question's answer once something is written in it. Give it a name with <c>.Aria("label", …)</c>.</summary>
public sealed partial class UiQuestionnaireInput : UiBlock
{
    /// <summary>What stands in it at first, as in answers saved before.</summary>
    public string? DefaultValue { get; set; }

    /// <summary>What stands in it, kept by the page: with <c>OnChange</c>.</summary>
    public string? Value { get; set; }

    /// <summary>What is written in it: text, a number, a day. <c>Text</c> when unset.</summary>
    public InputType? Type { get; set; }

    /// <summary>Said in it while it is empty. It is no name for it.</summary>
    public string? Placeholder { get; set; }

    /// <summary>Whether it takes no input.</summary>
    public bool? Disabled { get; set; }

    /// <summary>Runs with what stands in it, once the reader has changed it.</summary>
    public Callback<string> OnChange { get; set; }

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    private HTMLInputElement<string> Input()
    {
        var item = QuestionnaireItemScope.Here;
        var input = Markup.Input.Value(Value ?? DefaultValue ?? "").Type(Type ?? InputType.Text).Placeholder(Placeholder).Disabled(item.Disabled || Disabled == true)
            .Data(QuestionnairePrimitive.Mark, QuestionnairePrimitive.Said("Input", ("defaultValue", DefaultValue), ("disabled", Disabled == true ? true : null), ("held", Value is null ? null : true)));
        input = string.IsNullOrWhiteSpace(Value ?? DefaultValue) ? input : input.Name(item.Name);
        return OnChange.HasValue ? input.OnChange(OnChange) : input;
    }
}
