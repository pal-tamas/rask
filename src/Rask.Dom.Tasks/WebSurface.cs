using System;
using System.Linq;

namespace Rask.Core.Dom.Build;

// The families Rask.Web does NOT generate, though the snapshot's `web` list (every interface a window exposes that ships)
// holds them. A family is left out when it is a platform of its own that a component framework has no business proxying
// one round trip per call: 3D drawing and immersive sessions are written in the browser's own language, against a canvas
// or a session a component hands over, not as thousands of awaitable C# members.
//
// To bring a family back, delete its line from Excluded and rebuild Rask.Web and Rask.Wasm: the public-API analyzers
// (RS0016) then name every member it adds, and scripts/public-api/record.py writes them into src/Rask.Web/PublicAPI and
// src/Rask.Wasm/PublicAPI (WebGL and WebGPU land in Rask.Wasm, which WebHost.Families decides). The snapshot keeps every
// family (the mdn follower moves it unfiltered), so neither leaving one out nor bringing it back needs a refresh.
internal static class WebSurface
{
    // Each family by the prefix MDN names its interfaces with.
    private static readonly string[] Excluded =
    {
        "WebGL", // WebGL 1 and 2 (WebGLRenderingContext, WebGL2RenderingContext, the objects both share) and its extensions
        "GPU",   // WebGPU (GPUDevice, GPUCanvasContext, …), reached from Navigator.gpu
        "XR",    // WebXR (XRSystem, XRSession, …), reached from Navigator.xr
    };

    public static bool IsExcluded(string name) =>
        Excluded.Any(f => name.StartsWith(f, StringComparison.Ordinal))
        || (Excluded.Contains("WebGL", StringComparer.Ordinal) && WebHost.IsWebGlExtension(name));
}
