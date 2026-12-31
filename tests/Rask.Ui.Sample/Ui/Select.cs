// Select, taken out of Rask.Ui: shadcn/ui 00d00f6, nova. It is yours to change.
using static Rask.Tailwind;

namespace Parcels;

// Ui.Select itself is Base UI's Select.Root: it draws nothing, and stays the package's.
public abstract partial class Ui
{
    public enum SelectTriggerSize { Sm }
}

public sealed partial class UiSelectGroup : ComponentProps
{
    protected override Component? Render() =>
        SelectPrimitive.Group.Data("slot", "select-group").Class(Cn("scroll-my-1 p-1", Class)).With(Props)[Children];
}

public sealed partial class UiSelectValue : SelectPrimitive.ValueProps
{
    protected override Component? Render() =>
        SelectPrimitive.Value.Data("slot", "select-value").Class(Cn("flex flex-1 text-left", Class)).With(Props)[Children];
}

public sealed partial class UiSelectTrigger : ComponentProps
{
    public Ui.SelectTriggerSize? Size { get; set; }

    protected override Component? Render() =>
        SelectPrimitive.Trigger.Data(("slot", "select-trigger"), ("size", Size is Ui.SelectTriggerSize.Sm ? "sm" : "default")).Class(Cn("flex w-fit items-center justify-between gap-1.5 rounded-lg border border-input bg-transparent py-2 pr-2 pl-2.5 text-sm whitespace-nowrap transition-colors outline-none select-none focus-visible:border-ring focus-visible:ring-3 focus-visible:ring-ring/50 disabled:cursor-not-allowed disabled:opacity-50 aria-invalid:border-destructive aria-invalid:ring-3 aria-invalid:ring-destructive/20 data-placeholder:text-muted-foreground data-[size=default]:h-8 data-[size=sm]:h-7 data-[size=sm]:rounded-[min(var(--radius-md),10px)] *:data-[slot=select-value]:line-clamp-1 *:data-[slot=select-value]:flex *:data-[slot=select-value]:items-center *:data-[slot=select-value]:gap-1.5 dark:bg-input/30 dark:hover:bg-input/50 dark:aria-invalid:border-destructive/50 dark:aria-invalid:ring-destructive/40 [&_svg]:pointer-events-none [&_svg]:shrink-0 [&_svg:not([class*='size-'])]:size-4", Class)).With(Props)[
            Children,
            Lucide.ChevronDown.Class("pointer-events-none size-4 text-muted-foreground")
        ];
}

public sealed partial class UiSelectContent : ComponentProps
{
    public Ui.Side Side { get; set; } = Ui.Side.Bottom;

    public int SideOffset { get; set; } = 4;

    public Ui.Align Align { get; set; } = Ui.Align.Center;

    public int AlignOffset { get; set; }

    public bool AlignItemWithTrigger { get; set; } = true;

    protected override Component? Render() =>
        SelectPrimitive.Portal[
            SelectPrimitive.Positioner.Side(Side).SideOffset(SideOffset).Align(Align).AlignOffset(AlignOffset).AlignItemWithTrigger(AlignItemWithTrigger)[
                SelectPrimitive.Popup.Data(("slot", "select-content"), ("align-trigger", AlignItemWithTrigger ? "true" : "false")).Class(Cn("relative isolate z-50 max-h-(--available-height) w-(--anchor-width) min-w-36 origin-(--transform-origin) overflow-x-hidden overflow-y-auto rounded-lg bg-popover text-popover-foreground shadow-md ring-1 ring-foreground/10 duration-100 data-[align-trigger=true]:animate-none data-[side=bottom]:slide-in-from-top-2 data-[side=inline-end]:slide-in-from-left-2 data-[side=inline-start]:slide-in-from-right-2 data-[side=left]:slide-in-from-right-2 data-[side=right]:slide-in-from-left-2 data-[side=top]:slide-in-from-bottom-2 data-open:animate-in data-open:fade-in-0 data-open:zoom-in-95 data-closed:animate-out data-closed:fade-out-0 data-closed:zoom-out-95", Class)).With(Props)[
                    SelectPrimitive.List[Children]
                ]
            ]
        ];
}

public sealed partial class UiSelectLabel : ComponentProps
{
    protected override Component? Render() =>
        SelectPrimitive.GroupLabel.Data("slot", "select-label").Class(Cn("px-1.5 py-1 text-xs text-muted-foreground", Class)).With(Props)[Children];
}

public sealed partial class UiSelectItem : SelectPrimitive.ItemProps
{
    protected override Component? Render() =>
        SelectPrimitive.Item.Data("slot", "select-item").Class(Cn("relative flex w-full cursor-default items-center gap-1.5 rounded-md py-1 pr-8 pl-1.5 text-sm outline-hidden select-none data-active:bg-accent data-active:text-accent-foreground not-data-[variant=destructive]:data-active:**:text-accent-foreground data-disabled:pointer-events-none data-disabled:opacity-50 [&_svg]:pointer-events-none [&_svg]:shrink-0 [&_svg:not([class*='size-'])]:size-4 *:[span]:last:flex *:[span]:last:items-center *:[span]:last:gap-2", Class)).With(Props)[
            Span.Class("flex flex-1 shrink-0 gap-2 whitespace-nowrap")[Children],
            SelectPrimitive.ItemIndicator.Class("pointer-events-none absolute right-2 flex size-4 items-center justify-center")[
                Lucide.Check.Class("pointer-events-none")
            ]
        ];
}

public sealed partial class UiSelectSeparator : ComponentProps
{
    protected override Component? Render() =>
        SelectPrimitive.Separator.Data("slot", "select-separator").Class(Cn("pointer-events-none -mx-1 my-1 h-px bg-border", Class)).With(Props)[Children];
}
