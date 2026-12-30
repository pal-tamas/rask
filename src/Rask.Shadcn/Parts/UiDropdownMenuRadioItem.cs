namespace Rask.Shadcn;

/// <summary>shadcn's <c>DropdownMenuRadioItem</c>: one of the group's rows.</summary>
public sealed partial class UiDropdownMenuRadioItem : UiMenuChoice
{
    private MenuRadioScope? _group;

    /// <summary>What the group's <c>Value</c> is when it is chosen.</summary>
    public string? Value { get; set; }

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    private protected override bool IsChecked => Value is not null && MenuRadioScope.Here?.Chosen == Value;

    private protected override string Slot => "dropdown-menu-radio-item";

    private protected override string? PartRole => "menuitemradio";

    private protected override string? Look => Shadcn.Look.DropdownMenuRadioItem;

    private protected override string Indicator => "dropdown-menu-radio-item-indicator";

    /// <inheritdoc />
    protected override Component? Render()
    {
        _group = MenuRadioScope.Here;
        if (Disabled != true && !OnClick.HasValue)
        {
            OnClick = new Callback<PointerEvent>(_ => _group?.Choose(Value ?? "") ?? Task.CompletedTask);
        }

        return this;
    }
}
