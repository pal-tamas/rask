namespace Rask;

/// <summary>shadcn's <c>SidebarMenuSkeleton</c>: a row that is still being read.</summary>
public sealed partial class UiSidebarMenuSkeleton : UiBlock
{
    private int? _width;

    // Between half and nine tenths of the row, another for each: rows of one width look like a block.
    private string Width => (_width ??= 50 + (InstanceNumbers.Next() * 17 % 40)).ToString(CultureInfo.InvariantCulture) + "%";
}
