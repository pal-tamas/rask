namespace Rask;

/// <summary>shadcn's <c>CommandEmpty</c>: said while nothing matches what is typed.</summary>
public sealed partial class UiCommandEmpty : UiBlock
{
    /// <inheritdoc />
    protected override Component? Render() =>
        Box("command-empty", UiLook.CommandEmpty, ("rask-command-empty", ""), ("hidden", "")).Role("presentation")[Children ?? [RaskStrings.Get(RaskString.SelectEmpty, "No results found")]];
}
