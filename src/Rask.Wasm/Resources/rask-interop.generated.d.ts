// GENERATED from the [JSExport] and [JSImport] declarations in src/**/*.cs. Do not edit.
//
// The browser end of .NET's JS interop, stated once, in C#: each [JSExport] method is a member TypeScript may call,
// each [JSImport] a function a module has to export. rask-interop.generated.ts holds every module to its imports, and
// the runtime type-check compiles both, so a method renamed or retyped on either side fails CI instead of a browser.
//
// Written by tests/Rask.TypeScript.Tasks.Tests/Interop/InteropDeclarations.cs; InteropDeclarationTests fails while
// this file differs from what C# says, and prints the file it expected. To rewrite it:
//     RASK_UPDATE_GOLDEN=1 dotnet test tests/Rask.TypeScript.Tasks.Tests --filter FullyQualifiedName~InteropDeclarationTests

/** A `[JSMarshalAs<JSType.MemoryView>] Span<byte>` as JavaScript receives it: a view over .NET memory, valid only during the call. */
interface RaskMemoryView {
    set(source: Uint8Array, targetOffset?: number): void;
    copyTo(target: Uint8Array, sourceOffset?: number): void;
    slice(start?: number, end?: number): Uint8Array;
    readonly length: number;
    readonly byteLength: number;
    dispose(): void;
    readonly isDisposed: boolean;
}

/** `[JSExport]` on `Rask.Wasm.BrowserOffThreadChannel` — src/Rask.Wasm/OffThread/BrowserOffThreadChannel.cs. */
interface RaskWasmBrowserOffThreadChannelExports {
    Answered(id: number, frame: Uint8Array): void;
    Stopped(reason: string): void;
}

/** `[JSExport]` on `Rask.Wasm.JSInterop` — src/Rask.Wasm/JSInterop.cs. */
interface RaskWasmJSInteropExports {
    StopHostedServices(): Promise<void>;
    Dispatch(json: Uint8Array): Promise<void>;
    ReadsSettled(): Promise<void>;
    AskWho(): Promise<string>;
    EndInvokeJSResult(arguments: string): void;
    BeginDotNetInvoke(callId: string, assemblyName: string | null, methodIdentifier: string, dotNetObjectId: number, argsJson: string): void;
    PullDownload(token: string): Uint8Array;
}

/** `[JSExport]` on `Rask.Wasm.OffThreadHost` — src/Rask.Wasm/OffThread/OffThreadHost.cs. */
interface RaskWasmOffThreadHostExports {
    Start(mainAssembly: string, culture: string, baseAddress: string): Promise<void>;
    Handle(id: number, frame: Uint8Array): void;
    Cancel(id: number): void;
}

/** What `getAssemblyExports("Rask.Wasm")` resolves to: the assembly's `[JSExport]` classes, by namespace. */
interface RaskWasmAssemblyExports {
    Rask: {
        Wasm: {
            BrowserOffThreadChannel: RaskWasmBrowserOffThreadChannelExports;
            JSInterop: RaskWasmJSInteropExports;
            OffThreadHost: RaskWasmOffThreadHostExports;
        };
    };
}

/** `[JSImport]` from module "rask" — src/Rask.Wasm/JSInterop.cs. */
interface RaskModuleImports {
    setExports: (exports: object) => void;
    applyRender: (payload: RaskMemoryView) => void;
    hotReloadApplied: () => void;
    bootFailed: (message: string, detail: string | null) => void;
    getLocation: () => string;
    getBaseAddress: () => string;
    getCultureSignals: (cookieName: string, queryKey: string) => string;
    loadSatellites: (cultures: string[]) => Promise<void>;
    getBasePath: () => string;
    pushHistory: (url: string, replace: boolean) => void;
    leaveTo: (url: string, replace: boolean) => void;
    readFileChunk: (ref: string, offset: number, length: number) => Promise<unknown>;
    beginInvokeJS: (taskId: string, identifier: string, argsJson: string | null, resultType: number, targetInstanceId: string) => void;
    endDotNetInvoke: (resultJson: string) => void;
}

/** `[JSImport]` from module "rask-devtools" — src/Rask.DevTools/Browser/DevToolsWasmInterop.cs. */
interface RaskDevtoolsModuleImports {
    install: (frameDocument: string, onOpen: () => void, onEvent: (arg0: string) => void) => void;
    deliver: (frame: RaskMemoryView) => void;
}

/** `[JSImport]` from module "rask-worker" — src/Rask.Wasm/OffThread/OffThreadHost.cs. */
interface RaskWorkerModuleImports {
    answer: (id: number, frame: RaskMemoryView) => void;
}

/** `[JSImport]` from module "rask.offthread" — src/Rask.Wasm/OffThread/BrowserOffThreadChannel.cs. */
interface RaskOffthreadModuleImports {
    call: (id: number, frame: RaskMemoryView, culture: string) => void;
    cancel: (id: number) => void;
    restart: () => void;
    warm: (culture: string) => void;
}
