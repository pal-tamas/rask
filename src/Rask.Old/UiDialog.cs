using System.Globalization;
using Rask.Core.Forms;
using Rask.Core.Routing;

namespace Rask.Old;

/// <summary>
///     Flux's <c>flux:modal</c>: content in a layer above the page — a centred panel, or with
///     <see cref="Flyout" /> a sheet anchored to an edge.
/// </summary>
/// <remarks>
///     <para>
///     A real modal <c>&lt;dialog&gt;</c>: the top layer, the page behind made inert, focus kept inside it and
///     handed back to what opened it. Give it a <see cref="Name" /> and a <see cref="UiDialogTrigger" /> naming
///     it, and the browser opens it: the trigger is an invoker (<c>command="show-modal"</c>), so no handler
///     runs and nothing round-trips.
///     </para>
///     <para>
///     Set <see cref="Open" /> and the page owns the state instead, which is Rask's <c>wire:model</c>: the
///     dialog says <c>data-rask-modal-open</c> and the runtime shows and closes it to match — the same modal,
///     the same backdrop. <see cref="OnClose" /> is where the page learns that the reader closed it.
///     </para>
///     <para>
///     What Flux does in script the dialog asks the runtime for: <c>data-rask-modal</c> says which of Escape
///     and a press outside dismiss it, and <c>data-rask-lock="scroll"</c> holds the page still behind it.
///     </para>
///     <para>
///     <see cref="Lazy" /> is not Flux's: the content travels only while the modal is open. The browser still opens
///     it, and a field of its own tells the page so (<c>data-rask-modal-shown</c>).
///     </para>
/// </remarks>
public sealed partial class UiDialog : Component
{
    private static readonly UiPartMarker Marker = new("ui-modal");

    private static readonly UiPartMarker CloseMarker = new("ui-modal-close");

    // What every variant shares: fading and settling in over 150ms, leaving in 75, and the page dimmed behind.
    private const string Motion =
        "opacity-0 transition-all transition-discrete duration-75 ease-[ease] open:opacity-100 open:duration-150 "
        + "starting:open:opacity-0 open:[transform:translate(0)_scale(1)] backdrop:bg-[rgba(0,0,0,0.1)] backdrop:opacity-0 "
        + "backdrop:transition-all backdrop:transition-discrete backdrop:duration-75 backdrop:ease-[ease] "
        + "open:backdrop:opacity-100 open:backdrop:duration-150 starting:open:backdrop:opacity-0 "
        + "open:backdrop:[transform:translate(0)_scale(1)]";

    private const string Grows = "[transform:scale(0.95)] starting:open:[transform:scale(0.95)]";

    private const string Panel = "border-0 bg-white [:where(&)]:text-inherit shadow-lg ring ring-black/5 dark:bg-zinc-800 dark:ring-zinc-700";

    // The two sizes are defaults a call site's own `min-w-*` / `max-w-*` replaces, as they are in Flux.
    private const string Box = "[:where(&)]:m-auto [:where(&)]:rounded-xl [:where(&)]:p-6 [:where(&)]:min-w-xs [:where(&)]:max-w-xl";

    // A sheet against an edge, with a line on its page side that only dark mode draws.
    private const string Sheet = "fixed overflow-y-auto border-transparent bg-white [:where(&)]:text-inherit dark:border-zinc-700 dark:bg-zinc-800";

    private const string Floating = "fixed overflow-y-auto [:where(&)]:rounded-xl";

    private const string Bare = "[:where(&)]:m-auto border-0 bg-transparent [:where(&)]:p-0 [:where(&)]:text-inherit";

    // A wide side flyout: the whole width on a phone, up to 84rem from md, for a form with rows of fields.
    private const string WideSheet = "[:where(&)]:w-full md:w-[min(84rem,100vw)]";

    private readonly int _instance = InstanceNumbers.Next();

    // Whether the browser has a lazy modal open, as its field last said.
    private bool _shown;

    // Who hears a lazy modal open: a filter set's OnOpen, provided under the modal's name.
    private UiDialogOpening? _opening;

    /// <summary>What a <see cref="UiDialogTrigger" /> opens it by. Unique on the page: it is the dialog's id.</summary>
    public string? Name { get; set; }

    /// <summary>Anchors it to an edge of the viewport, full height, for longer forms.</summary>
    public bool? Flyout { get; set; }

    /// <summary>
    ///     Makes a side flyout wide — the whole width on a phone, up to 84rem from md — for a form with rows of fields.
    ///     Not Flux's, whose flyout is narrow: the owner's addition (2026-12-07). Unset, the flyout keeps Flux's width.
    /// </summary>
    public bool? Wide { get; set; }

    /// <summary>How it is drawn: the panel, a floating flyout, or nothing at all around the content.</summary>
    public Ui.DialogVariant? Variant { get; set; }

    /// <summary>The edge a flyout opens from. Right when unset.</summary>
    public Ui.DialogPosition? Position { get; set; }

    /// <summary>
    ///     What scrolls when the content is taller than the viewport: the dialog itself, or with
    ///     <see cref="Ui.DialogScroll.Body" /> the whole layer, so the panel runs off the bottom of the screen.
    /// </summary>
    public Ui.DialogScroll? Scroll { get; set; }

    /// <summary>Whether a click outside closes it. On unless this is <see langword="false" />.</summary>
    public bool? Dismissible { get; set; }

    /// <summary>Whether Escape closes it. On unless this is <see langword="false" />.</summary>
    public bool? Escapable { get; set; }

    /// <summary>Whether it shows the close button in its corner. On unless this is <see langword="false" />.</summary>
    public bool? Closable { get; set; }

    /// <summary>
    ///     Hands the open state to the page, in place of Flux's <c>wire:model</c>. Unset, a named modal is
    ///     opened by its triggers and the browser keeps the state.
    /// </summary>
    public bool? Open { get; set; }

    /// <summary>
    ///     Sends what it holds only while it is open. Closed, it is the dialog alone; its trigger opens it in the
    ///     browser as ever, and what it holds arrives in the one frame that answers the opening. Not Flux's: the owner's
    ///     choice (2026-10-21), for a panel of fields a page should not send to every reader who never opens it.
    /// </summary>
    /// <remarks>
    ///     Off by default, because a modal that opens with no server at all — <c>Ui.ConfirmLeave</c>, a ⌘K palette —
    ///     has to hold its content before anyone asks. With <see cref="Open" /> set, it holds it exactly while Open is true.
    /// </remarks>
    public bool? Lazy { get; set; }

    /// <summary>Runs when it closes, by any means. On the state-driven path this is where the page stops rendering it open.</summary>
    public Callback OnClose { get; set; }

    /// <summary>Runs when it is dismissed — a click outside or Escape — before <see cref="OnClose" />.</summary>
    public Callback OnCancel { get; set; }

    /// <summary>
    ///     The title at the top of what it holds, as Flux's examples title a modal: a large <see cref="UiHeading" />, clear of
    ///     the close button in its corner. Not Flux's: an addition the owner approved (2026-11-18, #1367) for the block every
    ///     example writes by hand. It names the dialog for a screen reader.
    /// </summary>
    public string? Heading { get; set; }

    /// <summary>
    ///     The sentence under the <see cref="Heading" />, as Flux's examples write it: a <see cref="UiText" /> two steps below.
    ///     Not Flux's: the owner's addition with <see cref="Heading" /> (2026-11-18, #1367).
    /// </summary>
    public string? Text { get; set; }

    /// <summary>Classes for the panel, added to its own: <c>md:w-96</c> sets the width.</summary>
    public string? Class { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        // Drawn by a page over its list (`[Over<CompaniesPage>]`) and left to itself: open while the page's address is,
        // and closing goes back to the list's address.
        if (Open is null && Name is null && Lazy != true && !OnClose.HasValue && Context.Get<OverRoute>() is { } over)
        {
            Open = true;
            OnClose = new Callback(over.Close);
        }

        // The dialog's id: what its own buttons, and a trigger, name in their commands.
        var id = Name ?? "ui-modal-" + _instance.ToString(CultureInfo.InvariantCulture);
        _opening = Lazy == true ? Context.Get<UiDialogOpening>(id) : null;
        var dialog = Dialog.Id(id).Class(Motion, Shape(), ScrollsBody ? null : Class).Data(Marks(id));

        // Its heading is its name, for a screen reader.
        if (Heading is not null)
        {
            dialog = dialog.Aria("labelledby", HeadingId(id));
        }

        if (OnClose.HasValue)
        {
            dialog = dialog.OnClose(OnClose);
        }

        // The dialog's own event: Escape raises it, and the runtime raises it for a press outside.
        if (OnCancel.HasValue)
        {
            dialog = dialog.OnCancel(OnCancel);
        }

        return Div.Class("inline").Data(Marker.With(null))[dialog[Shown(), Body(id)]];
    }

    // What it holds is a field the render cache cannot see, for a lazy one.
    /// <inheritdoc />
    protected override bool BypassRenderCache => Lazy == true;

    // Lazy, it holds its content while it is open: as the page says, or as the browser last told it.
    private bool Holds => Lazy != true || (Open ?? (Name is null || _shown));

    // A lazy modal its triggers open: the field the browser says it opened or closed through (rask-overlay.ts).
    private HTMLInputElement<string>? Shown()
    {
        if (Lazy != true || Open is not null || Name is null)
        {
            return null;
        }

        return Input.Value(_shown ? "true" : "false").Type(InputType.Hidden).Data("rask-modal-shown", "").OnChange(ToggledAsync);
    }

    private async Task ToggledAsync(string value)
    {
        var shown = string.Equals(value, "true", StringComparison.Ordinal);
        if (shown == _shown)
        {
            return;
        }

        _shown = shown;
        if (shown && _opening is { } opening)
        {
            await opening.Opened.Invoke().ConfigureAwait(false);
        }

        await Redraw().ConfigureAwait(false);
    }

    private bool IsFlyout => Flyout == true || Variant == Ui.DialogVariant.Flyout;

    private bool IsBare => Variant == Ui.DialogVariant.Bare;

    private bool ScrollsBody => Scroll == Ui.DialogScroll.Body && !IsFlyout && !IsBare;

    // Flux's marks — the dialog's name, and that it is a flyout — then what the runtime is asked for: how it
    // is dismissed, the page held still behind it and, when the page owns the state, whether it is open.
    private Dictionary<string, string?> Marks(string id)
    {
        var marks = new Dictionary<string, string?>(StringComparer.Ordinal) { ["modal"] = id };

        if (IsFlyout)
        {
            marks["ui-flyout"] = null;
        }

        marks["rask-modal"] = DismissedBy();
        marks["rask-lock"] = "scroll";

        if (Open is not null || Name is null)
        {
            marks["rask-modal-open"] = Open == false ? "false" : "true";
        }

        return marks;
    }

    private string DismissedBy() => (Dismissible != false, Escapable != false) switch
    {
        (true, true) => "any",
        (true, false) => "press",
        (false, true) => "escape",
        _ => "none",
    };

    // Flux's order: the focus placeholder, the content, the close button in the corner.
    private Component Body(string id)
    {
        Component? content = Holds ? Context.Provide(new UiDialogScope(id))[Content(id)] : null;

        if (IsBare)
        {
            return [FocusPlaceholder(), content];
        }

        Component?[] parts =
        [
            content,
            Closable == false
                ? null
                : Div.Class("absolute end-0 top-0 me-4 mt-4")[
                    Div.Class("inline").Data(CloseMarker.With(null))[CloseButton(id)]
                ]
        ];

        if (!ScrollsBody)
        {
            return [FocusPlaceholder(), .. parts];
        }

        // The layer scrolls, so the dialog fills the viewport and nothing is outside it: the panel is a box
        // inside, and the room around it is a button that asks the dialog to close as a press outside would.
        return
        [
            FocusPlaceholder(),
            Div.Class("relative flex min-h-full items-start justify-center p-4 sm:p-12")[
                Dismissible == false
                    ? null
                    : Outside().Class("absolute inset-0 size-full cursor-default border-0 bg-transparent").Attributes(UiDialogInvoker.Dismisses(id)),
                Div.Class("relative", Panel, Box, Class)[parts]
            ]
        ];
    }

    // Flux's examples' first block: the heading, large, the text two steps under it, then six steps to what follows.
    // The cross sits in the corner beside it, so its first line stops short of it.
    private Component? Head(string id)
    {
        if (Heading is null && Text is null)
        {
            return null;
        }

        // The first line clears the cross; a text under a heading stands two steps below it.
        var clear = Closable == false ? null : "pe-8";
        var under = Heading is null ? clear : "mt-2";
        return Div.Class(Children is null ? null : "mb-6")[
            Heading is { } heading ? Ui.Heading.Id(HeadingId(id)).Level(2).Lg.Class(clear)[heading] : null,
            Text is { } text ? Ui.Text.Class(under)[text] : null
        ];
    }

    private static string HeadingId(string id) => id + "-heading";

    // What it holds: its heading and text, when it has them, before the call site's children.
    private IEnumerable<Component?> Content(string id) => Head(id) is { } head ? [head, .. Children ?? []] : Children ?? [];

    // Takes the focus a dialog would otherwise give its first field, then leaves: nothing is ringed when it
    // opens, and the first Tab lands on the first control (ui.css hides it once it has done that).
    private static HTMLDivElement FocusPlaceholder() =>
        Div.TabIndex(-1).Attributes(("data-ui-focus-placeholder", null), ("autofocus", null));

    // Flux's own button, as Flux draws its corner: subtle, small, the mini cross — and a shade lighter at
    // rest in light mode than a subtle button is, which only important utilities can say over the button's own.
    private static UiButton CloseButton(string id) =>
        Ui.Button.Subtle.Sm.Icon(Ui.IconName.XMark).IconVariant(Ui.IconVariant.Mini).AriaLabel(RaskStrings.Get(RaskString.ModalClose, "Close modal"))
            .Class("text-zinc-400! hover:text-zinc-800! dark:text-zinc-500! dark:hover:text-white!")
            .Attributes(UiDialogInvoker.Closes(id));

    // What a press outside lands on where the dialog's own box is the whole viewport. Never in the tab order
    // or the accessibility tree: the close button and Escape are the keyboard's ways out.
    private static HTMLButtonElement Outside() =>
        Button.Type(ButtonType.Button).TabIndex(-1).Aria("hidden", "true");

    private string Shape()
    {
        if (ScrollsBody)
        {
            return "[:where(&)]:m-0 [:where(&)]:size-full max-h-none [:where(&)]:max-w-none overflow-y-auto border-0 bg-transparent [:where(&)]:p-0 [:where(&)]:text-inherit";
        }

        if (IsBare)
        {
            return UiClass.Compose(Bare, Grows);
        }

        if (!IsFlyout)
        {
            return UiClass.Compose(Panel, Box, Grows);
        }

        var position = Position ?? Ui.DialogPosition.Right;

        if (Variant == Ui.DialogVariant.Floating)
        {
            return UiClass.Compose(Panel, Floating, FloatingExtent(position), FloatingEdge(position), Slide(position));
        }

        var wide = Wide == true && position != Ui.DialogPosition.Bottom ? WideSheet : null;
        return UiClass.Compose(Sheet, Extent(position), Edge(position), Slide(position), wide);
    }

    // Held to its edge, and the margin on the page's side gives way; the line is on the side that faces the page.
    private static string Edge(Ui.DialogPosition position) => position switch
    {
        Ui.DialogPosition.Left => "[:where(&)]:m-0 [:where(&)]:me-auto border-e",
        Ui.DialogPosition.Bottom => "[:where(&)]:m-0 [:where(&)]:mt-auto border-t",
        _ => "[:where(&)]:m-0 [:where(&)]:ms-auto border-s",
    };

    private static string FloatingEdge(Ui.DialogPosition position) => position switch
    {
        Ui.DialogPosition.Left => "[:where(&)]:m-2 [:where(&)]:me-auto",
        Ui.DialogPosition.Bottom => "[:where(&)]:m-2 [:where(&)]:mt-auto",
        _ => "[:where(&)]:m-2 [:where(&)]:ms-auto",
    };

    // Where it comes in from, and leaves to.
    private static string Slide(Ui.DialogPosition position) => position switch
    {
        Ui.DialogPosition.Left => "[transform:scale(1)_translateX(-50px)] starting:open:[transform:scale(1)_translateX(-50px)]",
        Ui.DialogPosition.Bottom => "[transform:scale(1)_translateY(50px)] starting:open:[transform:scale(1)_translateY(50px)]",
        _ => "[transform:scale(1)_translateX(50px)] starting:open:[transform:scale(1)_translateX(50px)]",
    };

    // A side flyout is the viewport's height and at least 25rem wide from md, unless the call site says; a bottom one its width.
    private static string Extent(Ui.DialogPosition position) =>
        position == Ui.DialogPosition.Bottom
            ? "max-h-dvh [:where(&)]:w-full [:where(&)]:max-w-none"
            : "max-h-dvh min-h-dvh md:[:where(&)]:min-w-[25rem]";

    private static string FloatingExtent(Ui.DialogPosition position) =>
        position == Ui.DialogPosition.Bottom
            ? "max-h-[calc(100dvh-1rem)] w-[calc(100%-1rem)] max-w-none"
            : "max-h-[calc(100dvh-1rem)] min-h-[calc(100dvh-1rem)] md:[:where(&)]:min-w-[25rem]";
}
