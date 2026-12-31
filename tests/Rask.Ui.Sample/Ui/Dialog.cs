// Dialog, taken out of Rask.Ui: shadcn/ui 00d00f6, nova. It is yours to change.
using static Rask.Tailwind;

namespace Parcels;

// Ui.Dialog itself is Base UI's Dialog.Root: it draws nothing, and stays the package's.
public sealed partial class UiDialogTrigger : DialogPrimitive.TriggerProps
{
    protected override Component? Render() =>
        DialogPrimitive.Trigger.Data("slot", "dialog-trigger").With(Props)[Children];
}

public sealed partial class UiDialogClose : ComponentProps
{
    protected override Component? Render() =>
        DialogPrimitive.Close.Data("slot", "dialog-close").With(Props)[Children];
}

public sealed partial class UiDialogOverlay : ComponentProps
{
    protected override Component? Render() =>
        DialogPrimitive.Backdrop.Data("slot", "dialog-overlay").Class(Cn("fixed inset-0 isolate z-50 bg-black/10 duration-100 supports-backdrop-filter:backdrop-blur-xs data-open:animate-in data-open:fade-in-0 data-closed:animate-out data-closed:fade-out-0", Class)).With(Props)[Children];
}

public sealed partial class UiDialogContent : DialogPrimitive.PopupProps
{
    public bool ShowCloseButton { get; set; } = true;

    protected override Component? Render() =>
        DialogPrimitive.Portal[
            Ui.DialogOverlay,
            DialogPrimitive.Popup.Data("slot", "dialog-content").Class(Cn("fixed top-1/2 left-1/2 z-50 grid w-full max-w-[calc(100%-2rem)] -translate-x-1/2 -translate-y-1/2 gap-4 rounded-xl bg-popover p-4 text-sm text-popover-foreground ring-1 ring-foreground/10 duration-100 outline-none sm:max-w-sm data-open:animate-in data-open:fade-in-0 data-open:zoom-in-95 data-closed:animate-out data-closed:fade-out-0 data-closed:zoom-out-95", Class)).With(Props)[
                Children,
                ShowCloseButton ? DialogPrimitive.Close.Data("slot", "dialog-close")[
                    Ui.Button.Ghost.IconSm.Class("absolute top-2 right-2")[
                        Lucide.X,
                        Span.Class("sr-only")[Words.Close]
                    ]
                ] : null
            ]
        ];
}

public sealed partial class UiDialogHeader : ComponentProps
{
    protected override Component? Render() =>
        Div.Data("slot", "dialog-header").Class(Cn("flex flex-col gap-2", Class)).With(Props)[Children];
}

public sealed partial class UiDialogFooter : ComponentProps
{
    public bool ShowCloseButton { get; set; }

    protected override Component? Render() =>
        Div.Data("slot", "dialog-footer").Class(Cn("-mx-4 -mb-4 flex flex-col-reverse gap-2 rounded-b-xl border-t bg-muted/50 p-4 sm:flex-row sm:justify-end", Class)).With(Props)[
            Children,
            ShowCloseButton ? DialogPrimitive.Close[Ui.Button.Outline[Words.Close]] : null
        ];
}

public sealed partial class UiDialogTitle : DialogPrimitive.TitleProps
{
    protected override Component? Render() =>
        DialogPrimitive.Title.Data("slot", "dialog-title").Class(Cn("font-heading text-base leading-none font-medium", Class)).With(Props)[Children];
}

public sealed partial class UiDialogDescription : DialogPrimitive.DescriptionProps
{
    protected override Component? Render() =>
        DialogPrimitive.Description.Data("slot", "dialog-description").Class(Cn("text-sm text-muted-foreground *:[a]:underline *:[a]:underline-offset-3 *:[a]:hover:text-foreground", Class)).With(Props)[Children];
}
