namespace Rask;

/// <summary>shadcn's <c>InputGroupButton</c>: a small button inside a group. Ghost and <c>xs</c> unless a step says otherwise.</summary>
public sealed partial class UiInputGroupButton : UiBlock
{
    /// <summary>What pressing it does to the form it is in.</summary>
    public Ui.ButtonType? Type { get; set; }

    /// <summary>Whether it is disabled.</summary>
    public bool? Disabled { get; set; }

    /// <summary>Runs when it is pressed.</summary>
    public Callback OnClick { get; set; }

    /// <summary>The button it is, for a part that opens something with it.</summary>
    internal UiButton Plain() => (UiButton)Render()!;

    private UiButton Button(UiButton button) => OnClick.HasValue ? button.Disabled(Disabled).OnClick(() => OnClick.Invoke().AsTask()) : button.Disabled(Disabled);
}
