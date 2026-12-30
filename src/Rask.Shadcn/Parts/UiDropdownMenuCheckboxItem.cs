namespace Rask.Shadcn;

/// <summary>shadcn's <c>DropdownMenuCheckboxItem</c>: a row that is on or off. The menu stays open.</summary>
public sealed partial class UiDropdownMenuCheckboxItem : UiMenuChoice
{
    /// <summary>Whether it is on.</summary>
    public bool? Checked { get; set; }

    /// <summary>The member that says whether it is on.</summary>
    public Expression<Func<bool>>? Bind { get; set; }

    /// <summary>Runs with whether it is on, once that changed.</summary>
    public Callback<bool> OnCheckedChange { get; set; }

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    private protected override bool IsChecked => Bind is { } bind ? (bool)ExpressionAccessor.Parse(bind).Getter()! : Checked == true;

    private protected override string Slot => "dropdown-menu-checkbox-item";

    private protected override string? PartRole => "menuitemcheckbox";

    private protected override string? Look => Shadcn.Look.DropdownMenuCheckboxItem;

    private protected override string Indicator => "dropdown-menu-checkbox-item-indicator";

    /// <inheritdoc />
    protected override Component? Render()
    {
        if (Disabled != true && !OnClick.HasValue)
        {
            OnClick = new Callback<PointerEvent>(_ => Turn());
        }

        return this;
    }

    private async Task Turn()
    {
        var on = !IsChecked;
        if (Bind is { } bind)
        {
            ExpressionAccessor.Parse(bind).Setter(on);
        }

        await OnCheckedChange.Invoke(on);
    }
}
