using System.Reflection;
using Rask.Core.Live;

namespace Rask;

// The document defaults RaskApp and the WASM host hand the app's root — see RaskDocumentDefaults. Shared
// source, linked into both hosts, so the two cannot drift on what a page's <head> starts with.
internal static class RaskDocument
{
    // Written into the app's assembly by Rask.Tailwind when the project has Styles/app.css.
    internal const string StylesheetMetadata = "Rask.Stylesheet";

    // Written by Rask.Ui's targets when the app's stylesheet imports it: the app is drawn with the kit.
    internal const string UiStylesheetMetadata = "Rask.Ui.Stylesheet";

    // appStylesheetVersion: the server's content hash of the app's sheet, for its ?v= (the WASM host has none — its
    // static files are the web server's).
    public static RaskDocumentDefaults For(Assembly app, Func<string?>? appStylesheetVersion = null) =>
        new(StylesheetOf(app), appStylesheetVersion, drawsQuestions: Metadata(app, UiStylesheetMetadata) is not null && KitIsThere());

    /// <summary>Where the app's compiled stylesheet is served, relative to wwwroot; null when it has none.</summary>
    internal static string? StylesheetOf(Assembly app) => Metadata(app, StylesheetMetadata);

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
}
