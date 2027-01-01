using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Live;

namespace Rask;

/// <summary>shadcn's <c>SidebarProvider</c>: what an app's layout is written in, its <c>Ui.Sidebar</c> and its page beside each other.</summary>
/// <remarks>
///     <para><b>Usage</b></para>
///     <para>
///         <c>Ui.SidebarTrigger</c>, <c>Ui.SidebarRail</c> and Ctrl+B or Cmd+B open and close the sidebar in the browser, with no wait. The
///         browser remembers it for a week, and the next page is drawn as it was left. On a phone the same sidebar is a sheet over the
///         page, which closes when a link in it is followed.
///     </para>
///     <para><b>Width</b></para>
///     <para><c>--sidebar-width</c> and <c>--sidebar-width-mobile</c> on the provider say how wide its sidebar is.</para>
///     <para><b>Keyboard Shortcut</b></para>
///     <para>Ctrl+B, or Cmd+B on a Mac, opens and closes it.</para>
///     <para><b>Controlled Sidebar</b></para>
///     <para>Bound, the member is written as the reader opens and closes the sidebar.</para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// Ui.SidebarProvider[
///     Ui.Sidebar[
///         Ui.SidebarContent[
///             Ui.SidebarGroup[
///                 Ui.SidebarMenu[
///                     Ui.SidebarMenuItem[Ui.SidebarMenuButton.Href("/")[Lucide.Home, Span["Home"]]]
///                 ]
///             ]
///         ]
///     ],
///     Ui.SidebarInset[Ui.SidebarTrigger, P["The page"]]
/// ]
///     ]]></code>
/// </example>
public sealed partial class UiSidebarProvider : UiBlock
{
    private const string Expanded = "expanded", Collapsed = "collapsed";

    private readonly BrowserState _state = new();
    private bool? _open;

    /// <summary>Whether it is open for who has never closed it; open when unset.</summary>
    public bool? Open { get; set; }

    /// <summary>The member that says whether it is open. It wins over what the browser remembers.</summary>
    public Expression<Func<bool>>? Bind { get; set; }

    /// <summary>Runs with whether it is open, once that changed.</summary>
    public Callback<bool> OnOpenChange { get; set; }

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    private bool IsOpen => Bind is { } bind
        ? (bool)ExpressionAccessor.Parse(bind).Getter()!
        : StaysOpen(Children ?? []) || (_open ??= LiveRenderContext.Current?.Services?.GetService<Reader>()?.SidebarOpen ?? Open ?? true);

    private async Task Told(string state)
    {
        var open = string.Equals(state, Expanded, StringComparison.Ordinal);
        _state.Told(open);
        if (Bind is { } bind)
        {
            ExpressionAccessor.Parse(bind).Setter(open);
        }
        else
        {
            _open = open;
        }

        await OnOpenChange.Invoke(open);
    }

    // What the runtime reads and turns: whether it is open, by whose word, and whether it is this browser's to remember.
    private HTMLDivElement Root(HTMLDivElement box) => box.Style(Kit.Joined(box.Style, "--sidebar-width-mobile:" + SidebarWords.SidebarWidthMobile, ";")).Data(Pairs.Of(("rask-sidebar", _state.Says(IsOpen, Expanded, Collapsed)), Pairs.When(Bind is null, "rask-sidebar-remembered", "")));

    // The browser's word on it, told with every press.
    private IEnumerable<Component?> Inside(IEnumerable<Component?> children)
    {
        if (StaysOpen(children))
        {
            return children;
        }

        return [Input.Value(IsOpen ? Expanded : Collapsed).Type(InputType.Hidden).Data(("sidebar", "state"), ("rask-unguarded", "")).OnChange(new Callback<string>(Told)), .. children];
    }

    // Nothing in it but sidebars that can't be closed: there is nothing to tell.
    private static bool StaysOpen(IEnumerable<Component?> children) => children.OfType<Component>().ToList() is { Count: > 0 } all && all.TrueForAll(static child => child is UiSidebar { Collapsible: Ui.SidebarCollapsible.None });

    private Component Scoped(Component drawn) => Context.Provide(new SidebarScope(IsOpen))[drawn];
}
