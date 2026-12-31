namespace Rask;

/// <summary>shadcn's <c>CodeBlockCopyButton</c>: a button that copies <see cref="Value" />, in the press itself and with no round trip.</summary>
public sealed partial class UiCodeBlockCopyButton : UiButtonBase
{
    /// <summary>The text it copies.</summary>
    public string? Value { get; set; }

    // The browser copies, shows the tick for two seconds and tells a screen reader.
    private protected override (string Name, string? Value)[] Asks =>
        [("value", Value ?? ""), ("data-rask-copy", ""), ("data-rask-copied", RaskStrings.Get(RaskString.CodeBlockCopied, "Copied"))];

    private static Component?[] Copied(LucideIcon tick, LucideIcon usual) => [tick.Class("ui-when-copied"), usual.Class("ui-unless-copied")];
}
