namespace Rask;

/// <summary>A box whose inside is the browser's from the first paint on: no diff and no morph goes into it.</summary>
internal sealed partial class UiOpaque : Element
{
    /// <inheritdoc />
    protected override string TagName => "div";

    /// <inheritdoc />
    protected override bool OpaqueSubtree => true;
}
