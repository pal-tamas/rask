namespace Rask;

/// <summary>shadcn's <c>CodeBlockContent</c>: the code, as words or as lines.</summary>
public sealed partial class UiCodeBlockContent : UiPart
{
    private protected override string? PartStyle => string.Create(CultureInfo.InvariantCulture, $"counter-reset:line {(StartLine ?? 1) - 1}");

    // Code reads from left to right in any language, and the keyboard scrolls it once it has the focus.
    /// <inheritdoc />
    protected override void WriteAttributes(StringBuilder sb)
    {
        (Dir, TabIndex) = (Dir ?? Rask.Core.Dir.Ltr, TabIndex ?? 0);
        base.WriteAttributes(sb);
    }

    // Words with numbers beside them are cut into lines; words alone stay one text.
    private IEnumerable<Component?> Inside(IEnumerable<Component?> children)
    {
        Component?[] all = [.. children];
        return LineNumbers == true && all is [Text { Value: { } words }]
            ? (words.EndsWith('\n') ? words[..^1] : words).Split('\n').Select(static line => (Component?)Ui.CodeBlockLine[line])
            : all;
    }
}
