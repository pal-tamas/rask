// GENERATED from the [JSImport] declarations in src/**/*.cs. Do not edit.
//
// Holds each module .NET imports from to the functions rask-interop.generated.d.ts says it imports: a module that
// stops exporting one, or declares parameters the .NET marshaller does not pass, fails the runtime type-check. Nothing
// imports this file and no bundle contains it; it exists to be compiled. Module "rask-worker" is not a module but
// the object rask-worker.ts hands setModuleImports, which `satisfies RaskWorkerModuleImports` there. A function of the
// browser's own, imported from no module, is held to being one: a name the browser does not have fails here.
//
// Written by tests/Rask.TypeScript.Tasks.Tests/Interop/InteropDeclarations.cs; InteropDeclarationTests fails while
// this file differs from what C# says, and prints the file it expected. To rewrite it:
//     RASK_UPDATE_GOLDEN=1 dotnet test tests/Rask.TypeScript.Tasks.Tests --filter FullyQualifiedName~InteropDeclarationTests

import type * as rask from "./rask.wasm.js";
import type * as raskDevtools from "../../Rask.DevTools/Resources/rask-devtools-wasm.js";
import type * as raskOffthread from "./rask-offthread.js";

type Implements<TImports, TModule extends TImports> = TModule;

export type RaskModule = Implements<RaskModuleImports, typeof rask>;
export type RaskDevtoolsModule = Implements<RaskDevtoolsModuleImports, typeof raskDevtools>;
export type RaskOffthreadModule = Implements<RaskOffthreadModuleImports, typeof raskOffthread>;

type Functions<TFunctions extends ((...args: never[]) => unknown)[]> = TFunctions;

export type BrowserFunctions = Functions<[
    typeof globalThis.Element.prototype.scrollIntoView.call,
    typeof globalThis.Response.prototype.text.call,
    typeof globalThis.document.getElementById,
    typeof globalThis.document.querySelectorAll,
    typeof globalThis.fetch,
]>;
