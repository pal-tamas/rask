namespace Rask;

/// <summary>shadcn's <c>CommandEmpty</c>: said while nothing matches what is typed.</summary>
public sealed partial class UiCommandEmpty : UiBlock
{
    private static HTMLDivElement Empty(HTMLDivElement words) => words.Data(("rask-command-empty", ""), ("hidden", ""));

    private IEnumerable<Component?> Inside(IEnumerable<Component?> children) => Children is null ? [RaskStrings.Get(RaskString.SelectEmpty, "No results found")] : children;
}
