namespace Rask.Shadcn;

/// <summary>shadcn's <c>DropdownMenuRadioGroup</c>: rows of which one is chosen. The menu stays open.</summary>
public sealed partial class UiDropdownMenuRadioGroup : UiBlock
{
    /// <summary>The chosen row's <c>Value</c>.</summary>
    public string? Value { get; set; }

    /// <summary>The member that holds the chosen row's <c>Value</c>.</summary>
    public Expression<Func<string>>? Bind { get; set; }

    /// <summary>Runs with the chosen row's <c>Value</c>.</summary>
    public Callback<string> OnValueChange { get; set; }

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    private async Task Choose(string value)
    {
        if (Bind is { } bind)
        {
            ExpressionAccessor.Parse(bind).Setter(value);
        }

        await OnValueChange.Invoke(value);
    }

    /// <inheritdoc />
    protected override Component? Render() =>
        Box("dropdown-menu-radio-group", null).Role("group")[
            Context.Provide(new MenuRadioScope(Bind is { } bind ? ExpressionAccessor.Parse(bind).Getter() as string : Value, Choose))[Children ?? []]
        ];
}
