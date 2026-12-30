namespace Rask;

/// <summary>shadcn's <c>SidebarMenuSkeleton</c>: a row that is still being read.</summary>
public sealed partial class UiSidebarMenuSkeleton : UiBlock
{
    private int? _width;

    /// <summary>Whether the row has an icon.</summary>
    public bool? ShowIcon { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        // Between half and nine tenths of the row, another for each: rows of one width look like a block.
        _width ??= 50 + InstanceNumbers.Next() * 17 % 40;
        return Box("sidebar-menu-skeleton", UiLook.SidebarMenuSkeleton, ("sidebar", "menu-skeleton"))[
            ShowIcon == true ? Ui.Skeleton.Class(UiLook.SidebarMenuSkeletonIcon).Data("sidebar", "menu-skeleton-icon") : null,
            Ui.Skeleton.Class(UiLook.SidebarMenuSkeletonText).Data("sidebar", "menu-skeleton-text")
                .Style(string.Create(CultureInfo.InvariantCulture, $"--skeleton-width:{_width}%"))
        ];
    }
}
