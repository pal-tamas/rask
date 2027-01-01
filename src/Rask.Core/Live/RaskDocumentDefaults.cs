namespace Rask.Core.Live;

// What a Rask-owned host writes into every document around the app, so App.cs does not have to: the
// charset and viewport, the dark-mode script and the app's compiled stylesheet. RaskApp and the WASM host
// register one and set it on the app's own root; a hand-wired MapRask host and a mounted app (the operator
// console) register none and build their own.
//
// Data, not markup: the root builds the tags (see RootErrorBoundary), so the hosts need no chain entries.
internal sealed class RaskDocumentDefaults(
    string? appStylesheet,
    Func<string?>? appStylesheetVersion = null,
    bool drawsQuestions = false)
{
    // The app's own compiled stylesheet, relative to wwwroot (Rask.Tailwind records it as
    // Rask.Stylesheet); null when the app has none.
    public string? AppStylesheet { get; } = appStylesheet;

    // The app sheet's content hash, asked at each document so a rebuilt sheet gets a new address; null where
    // the host does not serve the sheet itself (WASM), and then the link carries no ?v=.
    public Func<string?>? AppStylesheetVersion { get; } = appStylesheetVersion;

    // Whether the app's kit draws the dialogs .Confirm("…") and an unsaved form ask in (KitParts). They stand after the app: one it draws itself comes
    // first in the page, and is the one asked in.
    public bool DrawsQuestions { get; } = drawsQuestions;
}
