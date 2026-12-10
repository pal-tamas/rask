using System;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>How an app's pages reach the browser: the <c>&lt;RaskRender&gt;</c> line of its project (<c>docs/render-modes.md</c>).</summary>
internal enum RenderMode
{
    /// <summary>Every page live on the server — the default, and what an absent or unknown value means.</summary>
    Server,

    /// <summary>Browser only: the server renders no page — the first paint is the publish-time prerender or the shell.</summary>
    Wasm,

    /// <summary>A live server first paint that switches in place to the browser once it is idle.</summary>
    Auto,
}

/// <summary>Reads <see cref="RenderMode" /> from the build, and what it makes of a browser-readiness finding.</summary>
internal static class RenderModes
{
    /// <summary>The MSBuild property, as analyzers see it.</summary>
    public const string Property = "build_property.RaskRender";

    /// <summary>The project's mode: <see cref="RenderMode.Server" /> when the property is absent, empty or not one of the three.</summary>
    public static RenderMode Of(AnalyzerOptions options) =>
        options.AnalyzerConfigOptionsProvider.GlobalOptions.TryGetValue(Property, out var value) ? Parse(value) : RenderMode.Server;

    /// <summary>The mode a written value names, in any case.</summary>
    public static RenderMode Parse(string? value)
    {
        var written = value?.Trim();
        return Is(written, "wasm") ? RenderMode.Wasm
            : Is(written, "auto") ? RenderMode.Auto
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
