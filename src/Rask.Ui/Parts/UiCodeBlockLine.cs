namespace Rask;

/// <summary>shadcn's <c>CodeBlockLine</c>: one line of code.</summary>
public sealed partial class UiCodeBlockLine : UiPart
{
    // An empty line holds a line break, so that a copied selection keeps it.
    private static IEnumerable<Component?> Inside(IEnumerable<Component?> children)
    {
        Component?[] all = [.. children];
        return all.All(static child => child is null or Text { Value.Length: 0 }) ? ["\n"] : all;
    }
}
