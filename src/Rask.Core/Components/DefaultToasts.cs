using Rask.Core.Messaging;
using static Rask.Markup;

namespace Rask.Core.Components;

// Rask's own look for toasts, for an app that places no toaster of its own: small, legible, out of the way. Inline styles — Core
// takes no styling dependency, as DefaultErrorPage does not.
internal static class DefaultToasts
{
    private const string StackStyle =
        "position:fixed;z-index:1000;pointer-events:none;display:flex;flex-direction:column;gap:.5rem;padding:1rem;"
        + "bottom:0;right:0;align-items:flex-end;";

    private const string BoxStyle =
        "pointer-events:auto;display:flex;gap:.75rem;align-items:flex-start;min-width:16rem;max-width:28rem;"
        + "padding:.75rem 1rem;border-radius:.5rem;box-shadow:0 4px 16px rgb(0 0 0/.18);"
        + "font:14px/1.4 system-ui,sans-serif;color:#fff;";

    private const string ButtonStyle =
        "margin-left:auto;background:none;border:1px solid rgb(255 255 255/.6);color:inherit;"
        + "border-radius:.375rem;padding:.125rem .5rem;font:inherit;cursor:pointer;";

    private const string LinkStyle = "display:block;margin-top:.25rem;color:inherit;text-decoration:underline;";

    private const string CloseStyle =
        "background:none;border:none;color:inherit;font:inherit;cursor:pointer;opacity:.8;padding:0 .125rem;";

    // The host's own, for an app that mounts none: Rask's plain toasts, at the bottom end for five seconds.
    internal static ToastOutlet Outlet() => new()
    {
        Template = Render,
        BuiltIn = true,
        AutoDismissAfter = TimeSpan.FromSeconds(5),
        KeepsAcrossNavigation = false,
    };

    /// <summary>
    ///     Draws <paramref name="messages" /> stacked at the bottom end, each marked as Rask.Ui marks its own: what waits for a
    ///     toast, as <c>Page.Submit</c> of Rask.Testing.Playwright, finds it whoever draws it.
    /// </summary>
    /// <param name="messages">The toasts showing now.</param>
    /// <param name="dismiss">Removes one by id.</param>
    internal static Component Render(IReadOnlyList<ToastMessage> messages, Action<int> dismiss) =>
        Div.Style(StackStyle).Role("region").Aria("label", "Notifications")[
            messages.Select(m => Div.Key(m.Id).Style(BoxStyle + "background:" + Colour(m.Level) + ";")
                .Data(("slot", "toast")).Role(m.Level == ToastLevel.Error ? "alert" : "status")[
                    Div[
                        m.Title is { } title ? Strong.Style("display:block;")[title] : null,
                        m.Message,
                        m.Link is { } link ? A.Href(link.Href).Style(LinkStyle)[link.Label] : null
                    ],
                    m.Action is { } action ? ActionControl(action, () => dismiss(m.Id)) : null,
                    Button.Type(ButtonType.Button).Style(CloseStyle).Aria("label", "Dismiss").OnClick(() => dismiss(m.Id))["×"]
                ])
        ];

    // A link action stays a real link — a new tab, a copied address — and a button runs its handler, then goes.
    private static Component ActionControl(ToastAction action, Action dismiss) =>
        action.Href is { } href
            ? A.Href(href).Style(ButtonStyle + "text-decoration:none;")[action.Label]
            : Button.Type(ButtonType.Button).Style(ButtonStyle).OnClick(async () =>
            {
                await action.Run.Invoke();
                dismiss();
            })[action.Label];

    private static string Colour(ToastLevel level) => level switch
    {
        ToastLevel.Success => "#15803d",
        ToastLevel.Warning => "#b45309",
        ToastLevel.Error => "#b91c1c",
        _ => "#1d4ed8",
    };
}
