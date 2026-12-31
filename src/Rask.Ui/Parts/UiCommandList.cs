namespace Rask;

/// <summary>shadcn's <c>CommandList</c>: the commands, which scroll.</summary>
public sealed partial class UiCommandList : UiBlock
{
    private static HTMLDivElement List(HTMLDivElement list) => list.Id(CommandScope.Here?.ListId).TabIndex(-1);
}
