namespace Rask;

/// <summary>shadcn's <c>Toggle</c> over a member, or a value the page keeps.</summary>
/// <typeparam name="T"><c>bool</c> or <c>bool?</c>.</typeparam>
[RaskChainEntry("UiToggle")]
public sealed partial class UiBoundToggle<T> : UiBound<T>
{
    /// <summary>Its colours.</summary>
    public Ui.ToggleVariant? Variant { get; set; }

    /// <summary>How tall it is.</summary>
    public Ui.ToggleSize? Size { get; set; }

    /// <summary>Its <c>aria-*</c>.</summary>
    public IReadOnlyDictionary<string, string?>? Aria { get; set; }

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    private bool IsPressed => (object?)Current() is true;

    /// <inheritdoc />
    protected override Component? Render()
    {
        UiDrawing.Space(Children);
        var button = TogglePrimitive.Root(Bind is null ? Id : ControlId, IsPressed, IsLocked ? null : Turn);
        return UiToggle.Drawn(button.Aria(Pairs.With(Aria, [("pressed", IsPressed ? "true" : "false"), .. Names().Select(static n => (n.Key, n.Value))])), Class, Variant, Size)[Children ?? []];
    }

    private Task Turn() => IsLocked ? Task.CompletedTask : Commit((T)(object)!IsPressed);
}
