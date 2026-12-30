namespace Rask;

/// <summary>shadcn's <c>Toggle</c>: a button that stays pressed. <c>Ui.Toggle.Bind(() =&gt; r.Bold)[Lucide.Bold]</c>.</summary>
/// <remarks>It shows pressed at once, before the page has answered. One with an icon alone needs a name: <c>.Aria(("label", "Bold"))</c>.</remarks>
public sealed partial class UiToggle : UiBound<bool>
{
    private bool? _own;

    /// <summary>Its colours.</summary>
    public Ui.ToggleVariant? Variant { get; set; }

    /// <summary>How tall it is.</summary>
    public Ui.ToggleSize? Size { get; set; }

    /// <summary>Whether it is pressed at first, where nothing is bound.</summary>
    public bool? Pressed { get; set; }

    /// <summary>Its <c>aria-*</c>.</summary>
    public IReadOnlyDictionary<string, string?>? Aria { get; set; }

    /// <summary>Its <c>data-*</c>.</summary>
    public IReadOnlyDictionary<string, string?>? Data { get; set; }

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    private bool IsKept => Bind is null && !OnChange.HasValue;

    /// <inheritdoc />
    protected override Component? Render()
    {
        var pressed = IsKept ? _own ?? Pressed == true : Current();
        UiDrawing.Space(Children);
        var button = Markup.Button.Type(Rask.Core.ButtonType.Button).Id(Bind is null ? Id : ControlId).Class(ToggleLook.Of(Variant, Size), Class).Disabled(IsLocked)
            .Aria(Pairs.With(Aria, [("pressed", pressed ? "true" : "false"), .. Names().Select(static n => (n.Key, n.Value))]))
            .Data(Pairs.With(Data, ("slot", "toggle"), ("rask-pressed", pressed ? "true" : "false")));
        return (IsLocked ? button : button.OnClick(Turn))[Children ?? []];
    }

    private Task Turn()
    {
        if (IsKept)
        {
            _own = !(_own ?? Pressed == true);
            return Task.CompletedTask;
        }

        return IsLocked ? Task.CompletedTask : Commit(!Current());
    }
}
