using System.Reflection;
using Rask.Core.Live;

namespace Rask;

// The document defaults RaskApp and the WASM host hand the app's root — see RaskDocumentDefaults. Shared
// source, linked into both hosts, so the two cannot drift on what a page's <head> starts with.
internal static class RaskDocument
{
    // Written into the app's assembly by Rask.Tailwind when the project has Styles/app.css.
    internal const string StylesheetMetadata = "Rask.Stylesheet";

    // Written by Rask.Old's targets when the app's stylesheet imports the kit (rask-ui.css): the kit's classes
    // are in the app's own sheet, and linking the precompiled one beside it is two `@layer utilities` ranked
    // by link order — the app's `bg-white` over the kit's `dark:bg-zinc-800`.
    internal const string KitStylesheetMetadata = "Rask.Old.Stylesheet";

    // Written by Rask.Ui's targets when the app's stylesheet imports it: the app is drawn with that kit, and what the host
    // draws of its own (its toasts, its 404) is Rask's, not the old kit's.
    internal const string UiStylesheetMetadata = "Rask.Ui.Stylesheet";

    // appStylesheetVersion: the server's content hash of the app's sheet, for its ?v= (the WASM host has none — its
    // static files are the web server's).
    public static RaskDocumentDefaults For(Assembly app, bool kit, ToastOptions? toasts = null, Func<string?>? appStylesheetVersion = null) =>
        Defaults(app, kit && Metadata(app, UiStylesheetMetadata) is null, toasts ?? new ToastOptions(), appStylesheetVersion);

    /// <summary>Where the app's compiled stylesheet is served, relative to wwwroot; null when it has none.</summary>
    internal static string? StylesheetOf(Assembly app) => Metadata(app, StylesheetMetadata);

    private static RaskDocumentDefaults Defaults(Assembly app, bool kit, ToastOptions toasts, Func<string?>? appStylesheetVersion) =>
        new(
            kit && Metadata(app, KitStylesheetMetadata) is null ? UiStylesheet.Href : null,
            StylesheetOf(app),
            // Toasts are always built in: the kit's look with the kit on, Rask's own without it.
            kit
                ? (messages, dismiss) => UiToast.Messages(messages, dismiss, toasts)
                : (messages, dismiss) => Rask.Core.Components.DefaultToasts.Render(
                    messages, dismiss, Top(toasts.Position), Align(toasts.Position)),
            toasts.Duration,
            // The kit's toast counts down in the browser, where the countdown waits for the pointer.
            toastsTimeThemselves: kit,
            // …and keeps its host on the page with no toast showing, so one arriving is a diff.
            toastsKeepTheirPlace: kit,
            appStylesheetVersion: appStylesheetVersion,
            // The built-in 404 and 403, inside the app's frame: the kit's callouts with the kit on, Rask's own without it.
            notFound: kit ? () => Ui.NotFound : null,
            forbidden: kit ? () => Ui.Forbidden : null,
            // What a form refuses and none of its parts says, in the callout a refusal stands in.
            formRefused: kit ? static messages => Ui.Callout.Danger.Class("mt-6")[messages.Select(static message => Ui.CalloutText.Key(message)[message])] : null,
            drawsQuestions: Metadata(app, UiStylesheetMetadata) is not null && KitIsThere());

    // The kit says what it draws from its module initializer, which runs as something of it is first used: asked for here, before the first page.
    private static bool KitIsThere()
    {
        try
        {
            System.Runtime.CompilerServices.RuntimeHelpers.RunModuleConstructor(Assembly.Load("Rask.Ui").ManifestModule.ModuleHandle);
            return true;
        }
        catch (FileNotFoundException)
        {
            // The browser half of an app whose server half alone draws with the kit.
            return false;
        }
    }

    private static string? Metadata(Assembly app, string key) =>
        app.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => string.Equals(a.Key, key, StringComparison.Ordinal))?.Value;

    private static bool Top(Ui.ToastPosition position) =>
        position is Ui.ToastPosition.TopEnd or Ui.ToastPosition.TopCenter or Ui.ToastPosition.TopStart;

    private static string Align(Ui.ToastPosition position) => position switch
    {
        Ui.ToastPosition.BottomStart or Ui.ToastPosition.TopStart => "start",
        Ui.ToastPosition.BottomCenter or Ui.ToastPosition.TopCenter => "center",
        _ => "end",
    };
}
