namespace Rask.Batteries.Generators.Analyzers;

/// <summary>How an app's pages reach the browser: the <c>&lt;RaskRender&gt;</c> line of its project (<c>https://rask.sh/docs/guides/render-modes/</c>).</summary>
internal enum RenderMode
{
    /// <summary>Every page live on the server — the default, and what an absent or unknown value means.</summary>
    Server,

    /// <summary>Browser only: the server renders no page — the first paint is the publish-time prerender or the shell.</summary>
    Wasm,

    /// <summary>A live server first paint that switches in place to the browser once it is idle.</summary>
    Auto,
}
