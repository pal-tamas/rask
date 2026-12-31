namespace Rask;

/// <summary>A part that is a link once it is given an address, a button once a press on it does something, and looks the same.</summary>
public abstract partial class UiPressPart : UiLinkPart
{
    private bool IsButton => Goal is null && (OnClick.HasValue || PlainTag is "button");

    /// <inheritdoc />
    protected override string? TagName => IsButton ? "button" : base.TagName;

    /// <inheritdoc />
    protected override void WriteAttributes(StringBuilder sb)
    {
        base.WriteAttributes(sb);
        if (IsButton)
        {
            AppendAttr(sb, "type", "button");
        }
    }
}
