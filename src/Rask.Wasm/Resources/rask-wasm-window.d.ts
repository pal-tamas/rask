// What rask.wasm.ts, main.ts and rask-wasm-api.ts read that lib.dom does not declare.

/** A web app manifest, as far as the injector rewrites it. */
interface RaskManifest {
    start_url?: string;
    scope?: string;
    theme_color?: string;
    icons?: { src?: string }[];
    screenshots?: { src?: string }[];
    shortcuts?: { url?: string; icons?: { src?: string }[] }[];
    /** Web Share Target: its action is a URL the injector makes absolute like the others. */
    share_target?: { action?: string };
    /** File Handling: each entry's action is likewise a URL. */
    file_handlers?: { action?: string }[];
}

// ---- The .NET WASM runtime's boot module ----------------------------------
//
// `./_framework/dotnet.js` is emitted by the WASM SDK into the published bundle; it does not exist
// in the source tree, so the import cannot be resolved at type-check time. Declared with only what
// the bootstrap calls.

declare module "*/dotnet.js" {
    interface DotnetHostBuilder {
        withApplicationArgumentsFromQuery(): DotnetHostBuilder;
        /** Fetches one of the runtime's files in the SDK's place; null leaves it to the SDK. */
        withResourceLoader(load: (type: string, name: string, uri: string, integrity: string) => Promise<Response> | null): DotnetHostBuilder;
        withModuleConfig(config: {
            onDownloadResourceProgress?(loaded: number, total: number): void;
        }): DotnetHostBuilder;
        create(): Promise<{
            getAssemblyExports(name: string): Promise<Record<string, never>>;
            runMain(): Promise<number>;
            INTERNAL: {
                /** Fetches and loads the app's resource assemblies of these cultures (a no-op for one it has none of). */
                loadSatelliteAssemblies(cultures: string[]): Promise<void>;
            };
        }>;
    }

    export const dotnet: DotnetHostBuilder;
}

interface Window {
    /**
     * Set by the WASM runtime the first time it applies a frame.
     *
     * The boot check asks the render path, not the DOM: the obvious test — "is the splash element
     * still in the document" — is wrong, because the morph patches the document in place and leaves
     * it connected, so it reported a boot failure for every successful boot.
     */
    __raskPainted?: boolean;

    /**
     * The `<details>` the reader folded or unfolded on a prerendered page before the first frame, each with the `open`
     * it was served with: set by main.js, read by the morph (rask-owned.ts `keepsOpen`), dropped by rask.wasm.js once
     * the first frame is on the page.
     */
    __raskFolds?: WeakMap<Element, boolean>;

    /**
     * The boot-failure reporter, published before the first await so a failure inside
     * `dotnet.create()` can already reach it — and so the managed side and rask.wasm share one
     * implementation rather than each growing half of one.
     */
    __raskBootFailed?: (message: string, detail?: string) => void;
}

/**
 * The assembly exports the .NET runtime hands the client at boot, reached through
 * `dotnetExports.Rask.Wasm.JSInterop`.
 *
 * The path is optional and every call site tests it, which is not defensiveness: the exports arrive
 * asynchronously, and a frame can be dispatched before the assembly the JSExports live in has finished
 * loading. The members are the ones C# exports, generated from its [JSExport] methods
 * (rask-interop.generated.d.ts) rather than copied here.
 */
interface RaskWasmExports {
    Rask?: {
        Wasm?: {
            JSInterop?: RaskWasmJSInteropExports;
        };
    };
}
