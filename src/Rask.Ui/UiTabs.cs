using System.Globalization;
using System.Linq.Expressions;
using Rask.Core.Forms;
using Rask.Core.Routing;

namespace Rask;

/// <summary>
///     Flux's <c>flux:tabs</c>: the row of <see cref="UiTab" />s, and the owner of which one is selected.
/// </summary>
/// <remarks>
///     <para>
///     The selected tab's <c>Name</c> is a value like any other control's: <c>.Bind(() =&gt; Tab)</c> two-way
///     binds it to a property, <c>.Value(_tab).OnChange(t =&gt; _tab = t)</c> leaves it with the page, and with
///     neither the row keeps track itself, starting on the tab that says <c>Selected</c> or else the first.
///     </para>
///     <para>
///     Inside a <see cref="UiTabGroup" /> it switches the panels beside it. On its own — a segmented
///     "List / Board / Timeline" — it is a choice the page reads from <c>OnChange</c>.
///     </para>
///     <para>
///     The keyboard is the runtime's, for any <c>role="tablist"</c>: the arrow keys move to the next tab that
///     is not disabled, wrapping at the ends, and select it as they go. Only the selected tab is a tab stop.
///     </para>
///     <para>
///     Selecting a tab is drawn in the browser, as Flux's script does it, and by itself sends the page
///     nothing. What the page reads is one hidden field in the row, bound like any other: a plain
///     <c>Bind</c> travels with the reader's next action, <c>.Live()</c> and <c>OnChange</c> hear it at once.
///     The page still has the last word: a tab it chooses itself is the one shown.
///     </para>
///     <para>
///     A <c>.Value(…)</c> nobody listens to is where the row starts, as a Flux tab group without
///     <c>wire:model</c> is purely the browser's: the reader's choice stands through every render after it,
///     sends nothing and leaves no field, and only a different value from the page selects another tab.
///     </para>
/// </remarks>
public sealed partial class UiTabs : Component
{
    private static readonly UiPartMarker Marker = new("ui-tabs");

    private string? _selected;

    // What the browser last said it shows, the tab last rendered, and how often the page chose another itself.
    private string? _told;
    private string? _drawn;
    private int _turn;

    // Whether the row switches a list, as the last render found it.
    private bool _switchesList;


    /// <summary>How the tabs are drawn. A row on a hairline unless this says otherwise.</summary>
    public Ui.TabsVariant? Variant { get; set; }

    /// <summary>How large the tabs are. Only <see cref="Ui.TabsVariant.Segmented" /> has a second size.</summary>
    public Ui.TabsSize? Size { get; set; }

    /// <summary>Scrolls the row sideways instead of letting it push the page wider than a phone.</summary>
    public bool? Scrollable { get; set; }

    /// <summary>Whether a scrollable row shows its scrollbar.</summary>
    public Ui.TabsScrollbar? ScrollableScrollbar { get; set; }

    /// <summary>
    ///     Fades a scrollable row's trailing edge while there are tabs past it, so the cut-off reads as "more".
    /// </summary>
    public bool? ScrollableFade { get; set; }

    public string? Class { get; set; }

    /// <summary>
    ///     The selected tab's name, when the page holds it. Unset, the row keeps track itself; set with no
    ///     <c>OnChange</c>, it is the tab the row starts on and the browser keeps track after.
    /// </summary>
    public string? Value { get; set; }

    /// <summary>Two-way binds the selected tab's name to a property: <c>.Bind(() =&gt; Tab)</c>.</summary>
    public Expression<Func<string>>? Bind { get; set; }

    /// <summary>
    ///     Writes the model as soon as it is chosen, and validates then:
    ///     <c>Ui.Tabs.Bind(() =&gt; m.Tab).Live()</c>. Flux's <c>wire:model.live</c>. Without it the choice is
    ///     written with the next action, and travels with that — Flux's <c>wire:model</c>.
    /// </summary>
    public bool? Live { get; set; }

    /// <summary>Runs when a tab is selected, with its name.</summary>
    public Callback<string> OnChange { get; set; }

    // What the row remembers is a field, and the scope is filled by the tabs as they render.
    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    /// <inheritdoc />
    protected override Component? Render()
    {
        var bound = Bind is { } bind ? ExpressionAccessor.Parse(bind) : null;
        var held = bound is not null ? bound.Getter() as string : Value;
        var variant = Variant ?? Ui.TabsVariant.Default;
        var chosen = string.IsNullOrEmpty(held) ? _selected : held;

        // The field takes only the name of a tab this render drew enabled, filled in as the tabs take their places.
        var offered = new OfferedOptions("tabs", bound?.PropertyName);
        // On its own — outside a tab group and a dialog's form — the row switches the list beneath it.
        var group = Context.Get<UiTabGroupScope>();
        var scope = new UiTabScope(variant, Size ?? Ui.TabsSize.Base, chosen, chosen is null && AnyTabSaysSelected())
        {
            Offered = offered,
            SwitchesList = group is null && !Context.Has<IOperationFormHost>(),
        };

        if (group is not null)
        {
            group.Tabs = scope;
        }

        _switchesList = scope.SwitchesList;

        var scrolls = Scrollable == true;
        var list = Div
            .Class(ListClass(variant, scope.Size, scrolls), Class)
            .Data(Marker.With(null, "rask-tabs", Says(chosen)))
            .Role("tablist")[
            Field(chosen, offered),
            Context.Provide(scope)[Children ?? []]
        ];

        return scrolls ? ScrollArea(list, variant) : list;
    }

    // The tab the page says is selected, behind a turn that moves only when the page chose it itself: what
    // answers the browser's own choice is an echo, which may come late and is not drawn over a later one.
    private string? Says(string? chosen)
    {
        var browser = _told ?? _drawn;
        if (browser is not null && !string.Equals(browser, chosen, StringComparison.Ordinal))
        {
            _turn++;
        }

        (_told, _drawn) = (null, chosen);
        return chosen is null ? null : string.Create(CultureInfo.InvariantCulture, $"{_turn} {chosen}");
    }

    // The one field the page reads the selected tab from, written by the runtime as a tab is chosen. A tab
    // chosen is never data the reader would lose, so a form that asks before it is left does not count it. It takes
    // only the name of a tab the reader could press (#1271): a forged one, or a disabled tab's, is refused.
    private HTMLInputElement<string>? Field(string? chosen, OfferedOptions offered)
    {
        if (Bind is { } bind)
        {
            var bound = Input.Bind(bind).Type(InputType.Hidden).Attributes(UiRuntimeMarks.NotFormData).AfterBind(ToldAsync)
                .TakingOnly(offered);
            return Live == true ? bound.Live() : bound;
        }

        // Unheard, the choice is the browser's alone: a field nobody reads would only be put back by each render.
        return OnChange.HasValue
            ? Input.Value(chosen ?? string.Empty).Type(InputType.Hidden).Attributes(UiRuntimeMarks.NotFormData)
                .OnChange(new Callback<string>(OfferedGuard.One(ToldAsync, offered)))
            : null;
    }

    private async Task ToldAsync(string name)
    {
        // Remembered even when the page holds the value: a page that stops passing one keeps the tab it was on.
        (_told, _selected) = (name, name);
        await OnChange.Invoke(name).ConfigureAwait(false);
        if (_switchesList)
        {
            FirstPage();
        }
    }

    // Another tab is another list: the page the list was on is no page of it, so the move the tab made — the page's own
    // Go.To or Go.With, or none — leaves the list's page key out, and the new tab starts at page one. Its filters and its
    // sort stay. A tab of a tab group, or of a dialog's form, switches no list.
    internal static void FirstPage()
    {
        if (Navigator.Current is not { } navigator)
        {
            return;
        }

        foreach (var key in UiListAddresses.Of(navigator.Route).PagesHeld())
        {
            Go.Without(key);
        }
    }

    // A later tab's `Selected` has to be known before the first tab renders, or the first would claim the row.
    private bool AnyTabSaysSelected() => (Children ?? []).Any(child => child is UiTab { Selected: true });

    // The hairline moves off the tablist onto a sibling: the tablist is as wide as its tabs, and the line
    // has to stay the width of the box they scroll in.
    private HTMLDivElement ScrollArea(Component list, Ui.TabsVariant variant) =>
        // Focusable from script and not a tab stop, as Flux's wrapper is.
        Div.Class("relative").TabIndex(-1)[
            variant == Ui.TabsVariant.Default
                ? Div.Class("absolute inset-x-0 bottom-0 h-px bg-zinc-800/10 dark:bg-white/20")
                : null,
            Div.Class(ScrollClass(ScrollableScrollbar == Ui.TabsScrollbar.Hide, ScrollableFade == true))[
                Div.Class("min-w-full shrink-0")[list]
            ]
        ];

    private static string ScrollClass(bool hidesScrollbar, bool fades) => (hidesScrollbar, fades) switch
    {
        (false, false) => "relative flex overflow-auto",
        (false, true) => "relative flex overflow-auto ui-tabs-fade",
        (true, false) => "relative flex overflow-auto [scrollbar-width:none] [&::-webkit-scrollbar]:hidden",
        (true, true) => "relative flex overflow-auto ui-tabs-fade [scrollbar-width:none] [&::-webkit-scrollbar]:hidden",
    };

    private static string ListClass(Ui.TabsVariant variant, Ui.TabsSize size, bool scrolls) => (variant, size) switch
    {
        (Ui.TabsVariant.Segmented, Ui.TabsSize.Sm) => "[:where(&)]:inline-flex h-8.5 [:where(&)]:p-[3px] [:where(&)]:rounded-lg cursor-default bg-zinc-800/5 dark:bg-white/10",
        (Ui.TabsVariant.Segmented, _) => "[:where(&)]:inline-flex h-10 [:where(&)]:p-1 [:where(&)]:rounded-lg cursor-default bg-zinc-800/5 dark:bg-white/10",
        (Ui.TabsVariant.Pills, _) => "[:where(&)]:flex h-8 [:where(&)]:gap-4 cursor-default",
        _ when scrolls => "[:where(&)]:flex h-10 [:where(&)]:gap-4 cursor-default border-b border-transparent",
        _ => "[:where(&)]:flex h-10 [:where(&)]:gap-4 cursor-default border-b border-zinc-800/10 dark:border-white/20",
    };
}
