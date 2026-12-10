using System;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>How an app's pages reach the browser: the <c>&lt;RaskRender&gt;</c> line of its project (<c>docs/render-modes.md</c>).</summary>
internal enum RenderMode
{
    /// <summary>Every page live on the server — the default, and what an absent or unknown value means.</summary>
    Server,

    /// <summary>Server HTML first, then the page runs in the browser and its data comes over the channel.</summary>
    Wasm,

    /// <summary>A live server page that moves in place into the browser once it is idle.</summary>
    Auto,

    /// <summary>Publish-time HTML or a shell, then the browser.</summary>
    Static,
}

/// <summary>Reads <see cref="RenderMode" /> from the build, and what it makes of a browser-readiness finding.</summary>
internal static class RenderModes
{
    /// <summary>The MSBuild property, as analyzers see it.</summary>
    public const string Property = "build_property.RaskRender";

    /// <summary>The project's mode: <see cref="RenderMode.Server" /> when the property is absent, empty or not one of the four.</summary>
    public static RenderMode Of(AnalyzerOptions options) =>
        options.AnalyzerConfigOptionsProvider.GlobalOptions.TryGetValue(Property, out var value) ? Parse(value) : RenderMode.Server;

    /// <summary>The mode a written value names, in any case.</summary>
    public static RenderMode Parse(string? value)
    {
        var written = value?.Trim();
        return Is(written, "wasm") ? RenderMode.Wasm
            : Is(written, "auto") ? RenderMode.Auto
            : Is(written, "static") ? RenderMode.Static
            : RenderMode.Server;
    }

    /// <summary>
    ///     A finding that only matters once the page runs in the browser: an Info on a server app, which keeps it in view for the day
    ///     the app moves, and an Error on every other.
    /// </summary>
    public static DiagnosticSeverity Severity(this RenderMode mode) =>
        mode == RenderMode.Server ? DiagnosticSeverity.Info : DiagnosticSeverity.Error;

    /// <summary>Whether a page of this mode runs in the browser at some point.</summary>
    public static bool RunsInBrowser(this RenderMode mode) => mode != RenderMode.Server;

    private static bool Is(string? written, string name) => string.Equals(written, name, StringComparison.OrdinalIgnoreCase);
}
