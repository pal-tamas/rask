using Rask.Core;
using Rask.Core.Components;
using Rask.Core.Routing;

namespace Rask.DevTools.Panel;

/// <summary>
///     The panel's chrome, and the one place its stylesheet is contributed.
/// </summary>
/// <remarks>
///     The panel's own sheet (<see cref="DevToolsStylesheet" />), inlined rather than linked: the panel stands in a frame
///     of its own, so the app's styles do not reach it and its own do not reach the app, and on a WASM page nothing serves
///     a file for it.
/// </remarks>
[Route("_rask-devtools")]
internal sealed partial class DevToolsLayout : Component
{
    /// <inheritdoc />
    protected override Component? HeadAssets =>
    [
        Title["Rask DevTools"],
        // Raw, because CSS is not HTML: encoding it would break every selector containing > or &.
        Style[Raw.Value(DevToolsStylesheet.Css)],
    ];

    /// <inheritdoc />
    protected override Component? Render()
    {
        // A second line, behind the host's: a live app session that navigates here over its socket is sent to load the
        // panel as a page (#1094), so the panel's admission runs. Should anything still render this layout outside the
        // panel's own shell, which alone provides the root marker, it shows nothing of the session it names.
        if (!Context.Has<DevToolsPanelRoot>())
        {
            return DevToolsNothing.Title("The Rask DevTools panel opens only in its own frame.").Text("Open it from the page's Rask pill.");
        }

        return Main.Class("p-3 text-sm sm:p-4")[Outlet];
    }
}
