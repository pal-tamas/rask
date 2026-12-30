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
///                     Ui.SidebarMenuItem[Ui.SidebarMenuButton.Href("/")[Lucide.House, Span["Home"]]]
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
        : _open ??= LiveRenderContext.Current?.Services?.GetService<Reader>()?.SidebarOpen ?? Open ?? true;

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

    /// <inheritdoc />
    protected override Component? Render()
    {
        var open = IsOpen;
        // The widths before what the call site says: its own win.
        return Div.Id(Id).Class(UiLook.SidebarProvider, Class)
            .Style("--sidebar-width:16rem;--sidebar-width-mobile:18rem;--sidebar-width-icon:3rem" + (Style is null ? "" : ";" + Style)).Aria(Aria)
            .Data(Pairs.With(Data, ("slot", "sidebar-wrapper"), ("rask-sidebar", _state.Says(open, Expanded, Collapsed)), Pairs.When(Bind is null, "rask-sidebar-remembered", "")))[
            // The browser's word on it, told with every press.
            Input.Value(open ? Expanded : Collapsed).Type(InputType.Hidden).Data(("sidebar", "state"), ("rask-unguarded", "")).OnChange(new Callback<string>(Told)),
            Context.Provide(new SidebarScope(open))[Children ?? []]
        ];
    }
}
