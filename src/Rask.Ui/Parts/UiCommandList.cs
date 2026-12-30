namespace Rask;

/// <summary>shadcn's <c>CommandList</c>: the commands, which scroll.</summary>
public sealed partial class UiCommandList : UiBlock
{
    /// <inheritdoc />
    protected override Component? Render()
    {
        Id ??= CommandScope.Here?.ListId;
        return Box("command-list", UiLook.CommandList).Role("listbox").TabIndex(-1)[Children ?? []];
    }
}
