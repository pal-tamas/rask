namespace Rask;

/// <summary>shadcn's <c>CommandInput</c>: what narrows the list. In a dialog it has the focus as it opens.</summary>
public sealed partial class UiCommandInput : UiBlock
{
    /// <summary>Shown while it is empty.</summary>
    public string? Placeholder { get; set; }

    /// <summary>Whether it takes no input.</summary>
    public bool? Disabled { get; set; }

    /// <summary>Runs with what is typed, for a list the page searches by itself.</summary>
    public Callback<string> OnValueChange { get; set; }

    private new HTMLInputElement<string> Input()
    {
        var input = Markup.Input.Of<string>().Role("combobox").Type(InputType.Text).Placeholder(Placeholder).Disabled(Disabled == true).Autocomplete("off").Autofocus(ModalScope.Here is not null).Data("rask-unguarded", "")
            .Aria(Pairs.Of(("expanded", "true"), ("autocomplete", "list"), ("controls", CommandScope.Here?.ListId), Pairs.When(Placeholder is not null, "label", Placeholder)));
        return OnValueChange.HasValue ? input.OnInput(OnValueChange) : input;
    }
}
