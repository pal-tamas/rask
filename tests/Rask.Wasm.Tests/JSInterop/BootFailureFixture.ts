// Drives the REAL src/Rask.Wasm/Browser/main.js on Jint with a stub DOM, and reports what the
// boot screen ended up showing. Companion to BootFailureReportingTests.cs; see that file for why
// this is worth running the script rather than a C# assertion over the file's text.
//
// Arguments (ScriptFixture.Run):  <path-to-main.js> <scenario>
//
// Scenarios — the three outcomes that have to be told apart:
//   runtime-fails    dotnet.create() rejects. The commonest real failure (a 404 on _framework, a
//                    wrong content type, an import-map/SRI drift) and the one #817 was opened for.
//   never-painted    every step resolves, but nothing ever morphed the document away.
//   already-painted  every step resolves and the app mounted. NEGATIVE CONTROL: the boot surface
//                    must stay silent, because painting an error over a live page would turn a
//                    working app into a broken-looking one.
//   prerendered-runtime-fails
//                    runtime-fails on a PRERENDERED page, which has no splash: the page itself is on
//                    screen and dead. It used to say nothing at all (CI run 49980611037).
//   prerendered-paints-later
//                    the browser counts its frames at once and has the page on the screen only after that: what
//                    comes first, the paint or the request for the runtime.
//   prerendered-unseen, prerendered-unseen-pressed
//                    a page in a tab nobody has looked at, which the browser doesn't paint: nothing ever tells of a
//                    paint. The ceiling starts it, or a press does, at once.
import {addModule, args, readText, report} from "../../Rask.TestSupport/ScriptFixtures/fixture.js";

const [mainJsPath, requested] = args;
const prerendered = requested.startsWith("prerendered-");
const scenario = prerendered ? requested.slice("prerendered-".length) : requested;

// --- stub DOM -------------------------------------------------------------------------------
//
// Deliberately a stub rather than jsdom: what is under test is what main.js paints when boot fails,
// and the three outcomes above are produced by controlling what `dotnet.create()` does — not by
// anything a real DOM would contribute.
interface StubElement {
    tagName: string;
    _children: StubElement[];
    textContent: string;
    className: string;
    style: Record<string, string>;
    hidden: boolean;
    isConnected: boolean;
    hasAttribute(name: string): boolean;
    getAttribute(name: string): string | null;
    setAttribute(name: string, value: string): void;
    appendChild(child: StubElement): StubElement;
    replaceChildren(...children: StubElement[]): void;
    querySelector(selector: string): StubElement | null;
}

function makeStubElement(tag: string): StubElement {
    const attrs = new Map<string, string>();
    const el: StubElement = {
        tagName: String(tag).toUpperCase(),
        _children: [],
        textContent: "",
        className: "",
        style: {},
        hidden: false,
        isConnected: true,
        hasAttribute: (name: string) => attrs.has(name),
        getAttribute: (name: string) => attrs.get(name) ?? null,
        setAttribute: (name: string, value: string) => void attrs.set(name, String(value)),
        appendChild: (child: StubElement) => {
            el._children.push(child);
            return child;
        },
        replaceChildren: (...children: StubElement[]) => {
            el._children = children;
        },
        querySelector: (sel: string) => el._children.find(c => `.${c.className}` === sel) ?? null,
    };
    return el;
}

/** The globals the boot module reaches for, which a bare JS engine does not have. */
const globals = globalThis as unknown as {
    document: unknown;
    window: unknown;
    addEventListener: (type: string, fn: (event: unknown) => void) => void;
    __raskPainted?: boolean;
    __raskBootFailed?: (message: string, detail?: string) => void;
};

const boot = makeStubElement("div");
boot.className = "rask-boot";

const head = makeStubElement("head");

// A document HAS a <html>. Leaving it off could not be told apart from the boot script crashing on it:
// main.ts reads an attribute from documentElement to decide whether the page is prerendered, and
// against a document without one that read threw at module top level and killed the boot — reported
// here as "the app never painted", which is true and says nothing about why.
const documentElement = makeStubElement("html");
const body = makeStubElement("body");

// A prerendered page: marked on <html>, no splash in it, and already loaded, so the boot's wait for the page to
// finish painting ends at once.
if (prerendered) {
    documentElement.setAttribute("data-rask-prerendered", "");
}

globals.document = {
    documentElement,
    head,
    body,
    readyState: "complete",
    createElement: (tag: string) => makeStubElement(tag),
    querySelector: (sel: string) => (sel === ".rask-boot" && !prerendered ? boot : null),
    addEventListener: () => {
    }
};
globals.window = globalThis;
(globalThis as unknown as {requestAnimationFrame: (fn: () => void) => void}).requestAnimationFrame = fn => fn();
(globalThis as unknown as {removeEventListener: () => void}).removeEventListener = () => {
};

// What happened in which order, where the browser tells of its first paint.
const order: string[] = [];
(globalThis as unknown as {__raskFixtureOrder: string[]}).__raskFixtureOrder = order;
const unseen = scenario.startsWith("unseen");
if (scenario === "paints-later" || unseen) {
    (globalThis as unknown as {PerformanceObserver: unknown}).PerformanceObserver = class {
        static supportedEntryTypes = ["paint"];
        constructor(private readonly heard: (said: {getEntriesByName: (name: string) => unknown[]}) => void) {
        }
        observe(): void {
            if (unseen) return;
            setTimeout(() => {
                order.push("painted");
                this.heard({getEntriesByName: name => name === "first-contentful-paint" ? [{}] : []});
            }, 400);
        }
        disconnect(): void {
        }
    };
}

const listeners = new Map<string, ((event: unknown) => void)[]>();
globals.addEventListener = (type: string, fn: (event: unknown) => void) => {
    if (!listeners.has(type)) listeners.set(type, []);
    listeners.get(type)!.push(fn);
};

if (unseen) {
    // The ceiling's fifteen seconds, without waiting for them.
    const wait = globalThis.setTimeout;
    (globalThis as unknown as {setTimeout: unknown}).setTimeout = (run: () => void, delay?: number) =>
        wait(() => {
            if (delay === 15_000) order.push("ceiling");
            run();
        }, delay === 15_000 ? 400 : delay);
}
if (scenario === "unseen-pressed") {
    setTimeout(() => {
        order.push("pressed");
        for (const heard of [...(listeners.get("click") ?? [])]) heard({});
    }, 50);
}

const consoleErrors: string[] = [];
const realError = console.error;
console.error = (...args: unknown[]) => {
    consoleErrors.push(args.map(String).join(" "));
};

// What "the app mounted" means: rask.wasm.js applied a frame and set __raskPainted. It does NOT mean the
// splash element went away — the morph patches the existing document in place, so the element main.js
// captured at import time is still connected afterwards.
//
// This fixture originally modelled mounting as `boot.isConnected = false`, which was an assumption about
// the morph that nothing had checked. main.js was written against that assumption and reported a boot
// failure for every successful boot; the browser gate caught it, the fixture did not, because the
// fixture encoded the same belief as the code. So the element deliberately stays connected here.
(globals as { __raskFixtureMounted?: () => void }).__raskFixtureMounted = () => {
    globals.__raskPainted = true;
};

// --- stub ./_framework/dotnet.js -----------------------------------------------------------
// main.js imports it by relative path, so main.js is stood up, in memory, in a directory that has one.
const dir = "/rask-boot";
const mainCopy = dir + "/main.js";
addModule(mainCopy, readText(mainJsPath));

const createBody = scenario === "runtime-fails"
    ? `const e = new Error("Failed to fetch dotnet.native.wasm");
       e.stack = "Error: Failed to fetch dotnet.native.wasm\\n    at boot (_framework/dotnet.js:1:1)";
       return Promise.reject(e);`
    : `return Promise.resolve({
           getAssemblyExports: async () => ({}),
           runMain: async () => { ${scenario === "already-painted" ? "globalThis.__raskFixtureMounted();" : ""} return 0; }
       });`;

addModule(dir + "/_framework/dotnet.js", `
globalThis.__raskFixtureOrder.push("asked");
const chain = {
    withApplicationArgumentsFromQuery() { return chain; },
    withModuleConfig() { return chain; },
    withResourceLoader(load) { globalThis.__raskFixtureLoader = typeof load; return chain; },
    create() { ${createBody} }
};
export const dotnet = chain;
`);

// main.js also imports ./rask.wasm.js once the runtime is up. The real one is a 4000-line bundle
// that wants a full DOM; only setExports and setSatelliteLoader are reached here, so stub that much.
addModule(dir + "/rask.wasm.js", "export function setExports() {}\nexport function setSatelliteLoader() {}\n");

let threw = false;
try {
    await import(mainCopy);
} catch (e) {
    // A failing boot reports and then RETHROWS — keeping the failure visible to the runtime's own
    // channels — so an exception here is part of the contract, not a fixture problem.
    threw = true;
}

// Where the failure went: the splash on a shell, a bar the boot added to the body on a prerendered page.
const surface = prerendered ? body._children[0] : boot;
const panel = surface?._children[0];
const children = panel?._children ?? [];
const paragraphs = children.filter(c => c.tagName === "P");

report({
    scenario,
    threw,
    bootErrorAttributeSet: surface?.hasAttribute("data-rask-boot-error") ?? false,
    surfaceClass: surface?.className ?? "",
    surfaceRole: surface?.getAttribute("role") ?? "",
    heading: children.find(c => c.tagName === "H1")?.textContent ?? "",
    summary: paragraphs[0]?.textContent ?? "",
    detail: children.find(c => c.tagName === "PRE")?.textContent ?? "",
    styleInjected: head._children.some(c => c.tagName === "STYLE"),
    consoleErrors,
    order,
    fetchesInTheBackground: (globalThis as { __raskFixtureLoader?: string }).__raskFixtureLoader === "function",
    unhandledRejectionHandlerRegistered: (listeners.get("unhandledrejection") ?? []).length > 0,
    errorHandlerRegistered: (listeners.get("error") ?? []).length > 0,
    bootFailedHookExposed: typeof globals.__raskBootFailed === "function"
});
console.error = realError;
