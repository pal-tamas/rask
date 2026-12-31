namespace Rask.Core.Live;

// What a Rask-owned host writes into every document around the app, so App.cs does not have to: the
// charset and viewport, the dark-mode script, the kit's stylesheet FIRST (it declares the @layer
// order for the whole document) and the app's compiled stylesheet. RaskApp and the WASM host
// register one and set it on the app's own root; a hand-wired MapRask host and a mounted app (the operator
// console) register none and build their own.
//
// Data, not markup: the root builds the tags (see RootErrorBoundary), so the hosts need no chain entries
// and Rask.Core needs no reference to the kit.
internal sealed class RaskDocumentDefaults(
    Func<string?, string>? kitStylesheet,
    string? appStylesheet,
    Func<IReadOnlyList<Messaging.ToastMessage>, Action<int>, Component>? toasts = null,
    TimeSpan? toastDuration = null,
    bool toastsTimeThemselves = false,
    bool toastsKeepTheirPlace = false,
    Func<string?>? appStylesheetVersion = null,
    Func<Component>? notFound = null,
    Func<Component>? forbidden = null,
    Func<IReadOnlyList<string>, Component>? formRefused = null,
    bool drawsQuestions = false)
{
    /// <summary>The defaults of the app the work in progress renders for; null outside a render, or for a host that registers none.</summary>
    internal static RaskDocumentDefaults? Current =>
        LiveRenderContext.Current?.Services?.GetService(typeof(RaskDocumentDefaults)) as RaskDocumentDefaults;

    // What the built-in not-found page draws inside the app's frame (Ui.NotFound with the kit on); null draws Rask's own.
    public Func<Component>? NotFound { get; } = notFound;

    // What stands in the outlet of a page the signed-in person may not open (Ui.Forbidden with the kit on); null draws
    // Rask's own sentence.
    public Func<Component>? Forbidden { get; } = forbidden;

    // What a form says of a refused submit that no part of it draws (the kit's callout with the kit on); null draws Rask's own.
    public Func<IReadOnlyList<string>, Component>? FormRefused { get; } = formRefused;

    // Whether the app's kit draws the dialogs .Confirm("…") and an unsaved form ask in (KitParts). They stand after the app: one it draws itself comes
    // first in the page, and is the one asked in.
    public bool DrawsQuestions { get; } = drawsQuestions;

    // The app sheet's content hash, asked at each document so a rebuilt sheet gets a new address; null where
    // the host does not serve the sheet itself (WASM), and then the link carries no ?v=.
    public Func<string?>? AppStylesheetVersion { get; } = appStylesheetVersion;

    // The template draws its host with no toast to show too, so a toast arriving is a change inside it (the kit's does).
    public bool ToastsKeepTheirPlace { get; } = toastsKeepTheirPlace;

    // The template writes each toast's countdown for the browser to run, so the outlet starts none (the kit's does).
    public bool ToastsTimeThemselves { get; } = toastsTimeThemselves;

    // How the session's toasts look when the app mounts no ToastOutlet of its own — the kit's, or Rask's own with the
    // kit off. Null only for a host that draws none (a mounted app keeps its own document).
    public Func<IReadOnlyList<Messaging.ToastMessage>, Action<int>, Component>? Toasts { get; } = toasts;

    // How long a toast shows unless it says otherwise (c.Toasts.For).
    public TimeSpan ToastDuration { get; } = toastDuration ?? TimeSpan.FromSeconds(5);

    // The kit sheet's href for a path base; null when the app turned the kit off.
    public Func<string?, string>? KitStylesheet { get; } = kitStylesheet;

    // The app's own compiled stylesheet, relative to wwwroot (Rask.Tailwind records it as
    // Rask.Stylesheet); null when the app has none.
    public string? AppStylesheet { get; } = appStylesheet;

}
