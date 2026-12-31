// Card, taken out of Rask.Ui: shadcn/ui 00d00f6, nova. It is yours to change.
using static Rask.Tailwind;

namespace Parcels;

public abstract partial class Ui
{
    public enum CardSize { Sm }
}

public sealed partial class UiCard : ComponentProps
{
    public Ui.CardSize? Size { get; set; }

    protected override Component? Render() =>
        Div.Data(("slot", "card"), ("size", Size is Ui.CardSize.Sm ? "sm" : "default")).Class(Cn("group/card flex flex-col gap-(--card-spacing) overflow-hidden rounded-xl bg-card py-(--card-spacing) text-sm text-card-foreground ring-1 ring-foreground/10 [--card-spacing:--spacing(4)] has-data-[slot=card-footer]:pb-0 has-[>img:first-child]:pt-0 data-[size=sm]:[--card-spacing:--spacing(3)] data-[size=sm]:has-data-[slot=card-footer]:pb-0 *:[img:first-child]:rounded-t-xl *:[img:last-child]:rounded-b-xl", Class)).With(Props)[Children];
}

public sealed partial class UiCardHeader : ComponentProps
{
    protected override Component? Render() =>
        Div.Data("slot", "card-header").Class(Cn("group/card-header @container/card-header grid auto-rows-min items-start gap-1 rounded-t-xl px-(--card-spacing) has-data-[slot=card-action]:grid-cols-[1fr_auto] has-data-[slot=card-description]:grid-rows-[auto_auto] [.border-b]:pb-(--card-spacing)", Class)).With(Props)[Children];
}

public sealed partial class UiCardTitle : ComponentProps
{
    protected override Component? Render() =>
        Div.Data("slot", "card-title").Class(Cn("font-heading text-base leading-snug font-medium group-data-[size=sm]/card:text-sm", Class)).With(Props)[Children];
}

public sealed partial class UiCardDescription : ComponentProps
{
    protected override Component? Render() =>
        Div.Data("slot", "card-description").Class(Cn("text-sm text-muted-foreground", Class)).With(Props)[Children];
}

public sealed partial class UiCardAction : ComponentProps
{
    protected override Component? Render() =>
        Div.Data("slot", "card-action").Class(Cn("col-start-2 row-span-2 row-start-1 self-start justify-self-end", Class)).With(Props)[Children];
}

public sealed partial class UiCardContent : ComponentProps
{
    protected override Component? Render() =>
        Div.Data("slot", "card-content").Class(Cn("px-(--card-spacing)", Class)).With(Props)[Children];
}

public sealed partial class UiCardFooter : ComponentProps
{
    protected override Component? Render() =>
        Div.Data("slot", "card-footer").Class(Cn("flex items-center rounded-b-xl border-t bg-muted/50 p-(--card-spacing)", Class)).With(Props)[Children];
}
