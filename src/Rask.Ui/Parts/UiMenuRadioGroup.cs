namespace Rask;

/// <summary>Rows of which one is chosen. The menu stays open.</summary>
public abstract partial class UiMenuRadioGroup : UiBlock
{
    private protected abstract string BoxSlot { get; }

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
        Box(BoxSlot, null).Role("group")[
            Context.Provide(new MenuRadioScope(Bind is { } bind ? ExpressionAccessor.Parse(bind).Getter() as string : Value, Choose))[Children ?? []]
        ];
}
