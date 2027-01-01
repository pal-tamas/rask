// The built WASM client runtime, as main.ts sees it.
//
// `rask.wasm.js` beside this file is generated: esbuild bundles Resources/rask.wasm.ts into it. It is
// a SEPARATE entry point from main.ts rather than something main.ts bundles, because .NET imports it
// too — `JSHost.ImportAsync("rask", "./rask.wasm.js")` — and two copies of the runtime would mean two
// sets of document listeners and two render queues.
//
// So main.ts imports the artifact, not the source, and this declares the artifact's shape — by
// re-exporting the source's own declarations rather than copying them, so the two cannot disagree.
// TypeScript picks a `.d.ts` up automatically for the `.js` of the same name beside it, which is why
// this is a module rather than a `declare module` block — an ambient one cannot name a relative path.
//
// Only `setExports`, `setSatelliteLoader` and, on a still page, `still` are called from main.ts; everything else the module does, it does through
// [JSImport] declarations on the managed side (rask-interop.generated.d.ts).

export {setExports, setSatelliteLoader, still} from "../Resources/rask.wasm.js";
