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

    /// <inheritdoc />
    protected override Component? Render()
    {
        var input = Input.Of<string>().Type(InputType.Text).Id(Id).Placeholder(Placeholder).Disabled(Disabled == true).Autocomplete("off").Autofocus(ModalScope.Here is not null).Role("combobox")
            .Class(UiLook.CommandInput, Class).Style(Style).Data(Pairs.With(Data, ("slot", "command-input"), ("rask-unguarded", "")))
            .Aria(Pairs.With(Aria, ("expanded", "true"), ("autocomplete", "list"), ("controls", CommandScope.Here?.ListId), Pairs.When(Placeholder is not null, "label", Placeholder)));
        return Div.Class(UiLook.CommandInputWrapper).Data("slot", "command-input-wrapper")[
            Ui.InputGroup.Class(UiLook.CommandInputGroup)[
                OnValueChange.HasValue ? input.OnInput(OnValueChange) : input,
                Ui.InputGroupAddon[Lucide.Search.Class(UiLook.CommandInputIcon)]
            ]
        ];
    }
}
