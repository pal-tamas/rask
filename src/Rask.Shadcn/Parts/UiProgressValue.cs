namespace Rask.Shadcn;

/// <summary>shadcn's <c>ProgressValue</c>: how much is done, in per cent, or the words written inside.</summary>
public sealed partial class UiProgressValue : UiPart
{
    /// <inheritdoc />
    protected override string? TagName => "span";

    private protected override string Slot => "progress-value";

    private protected override string? Look => Shadcn.Look.ProgressValue;

    // The bar says it to assistive tech.
    private protected override void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria) => aria["hidden"] = "true";

    /// <inheritdoc />
    internal override Component?[]? ChildrenArray => null; // what is written is not all it draws

    /// <inheritdoc />
    protected override IEnumerable<Component?> RenderChildren() => Children is null ? [ProgressScope.Here?.Words] : base.RenderChildren();
}
