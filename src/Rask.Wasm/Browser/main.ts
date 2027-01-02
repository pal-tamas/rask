// Rask WASM bootstrap. Boots the .NET runtime and hands the assembly exports
// to rask.wasm.js (which .NET also imports via JSHost.ImportAsync) so click /
// input / submit handlers can dispatch into [JSExport] Dispatch.

export {}; // a module, for its `await`s: every import of it is made when it is needed

// The page is settling until the app has put its first frame on it (`data-rask-busy`, Rask.Core's rask-busy.ts).
// Marked here, before the first await, so it is on <html> before the document's `load`: a browser test that opens
// the page and waits for it (`page.WaitForRask()`) cannot look before the boot has begun. rask.wasm.js takes the
// mark over as it loads, and takes it off once that first frame is on the page.
document.documentElement?.setAttribute("data-rask-busy", "");

// Boot progress. On a slow link the runtime + assemblies are several MB, and the
// bare splash spinner can't be told apart from a hang. The runtime's built-in
// onDownloadResourceProgress callback reports how many boot resources have
// finished out of the total, which we render as a determinate bar.
//
// Resource-COUNT progress (what the callback gives), not bytes: framework assets
// are commonly served Brotli/gzip precompressed, so byte-based progress would
// have to reconcile encoded vs. decoded sizes; counts sidestep that. The bar
// stays hidden (spinner-only fallback) until the first progress tick arrives.
const boot = document.querySelector(".rask-boot");
const bootProgress = boot?.querySelector<HTMLElement>(".rask-boot__progress");
const bootFill = boot?.querySelector<HTMLElement>(".rask-boot__fill");
const bootLabel = boot?.querySelector<HTMLElement>(".rask-boot__label");

function renderBootProgress(loaded: number, total: number): void {
    if (!bootProgress || !(total > 0)) return;
    bootProgress.hidden = false;
    const pct = Math.min(100, Math.round((loaded / total) * 100));
    if (bootFill) bootFill.style.width = `${pct}%`;
    if (bootLabel) bootLabel.textContent = `Loading… ${pct}%`;
}

// ---------------------------------------------------------------------------
// Boot failure reporting.
//
// A WASM app that downloads its runtime and then fails to mount used to leave the
// splash spinner turning for ever: no console error, no page error, nothing on
// screen. A 404 on _framework, an import-map/SRI drift, an empty scoped-asset bake
// and a genuinely slow network all presented identically, which is what made every
// occurrence expensive to diagnose (#817).
//
// The markup and CSS live HERE rather than in the shell's index.html on purpose.
// There are several shells — the framework's, the samples', and the one `rask new`
// writes — and they have already drifted from one another; a user is free to write
// their own. Owning the failure surface in the one file every one of them loads
// means it cannot be missing from any of them, including shells that predate it.
const BOOT_ERROR_CSS = `
.rask-boot[data-rask-boot-error] { gap: 0.75rem; padding: 1.5rem; }
.rask-boot[data-rask-boot-error] svg,
.rask-boot[data-rask-boot-error] .rask-spin,
.rask-boot[data-rask-boot-error] .rask-boot__progress { display: none; }
.rask-boot__error {
    max-width: 46rem;
    text-align: left;
    font-family: system-ui, -apple-system, "Segoe UI", Roboto, sans-serif;
    color: #7f1d1d;
    background: #fef2f2;
    border: 1px solid #fecaca;
    border-radius: 0.75rem;
    padding: 1.25rem 1.5rem;
}
.rask-boot__error h1 { margin: 0 0 0.5rem; font-size: 1.0625rem; font-weight: 600; }
.rask-boot__error p { margin: 0 0 0.75rem; font-size: 0.875rem; line-height: 1.5; color: #991b1b; }
.rask-boot__error pre {
    margin: 0;
    padding: 0.75rem;
    max-height: 16rem;
    overflow: auto;
    font-size: 0.75rem;
    line-height: 1.5;
    white-space: pre-wrap;
    word-break: break-word;
    background: #fff;
    border: 1px solid #fecaca;
    border-radius: 0.5rem;
    color: #450a0a;
}
.rask-boot__error-hint { margin: 0.75rem 0 0; font-size: 0.8125rem; opacity: 0.85; }
.rask-boot-bar {
    position: fixed;
    inset: auto 1rem 1rem 1rem;
    z-index: 2147483647;
    display: flex;
    justify-content: center;
}
`;

let bootFailureReported = false;

/**
 * Render a boot failure where the visitor is already looking, and say what happened.
 *
 * Called from three places: this module's own catch, rask.wasm.js when the very first
 * frame is unusable, and .NET via the `bootFailed` JSImport — the managed side knows
 * far more about a managed exception than the JS side can infer from a rejection.
 *
 * @param {string} message  one line naming what failed
 * @param {string} [detail] stack / exception text, shown verbatim
 */
function reportBootFailure(message: string, detail?: string): void {
    // Always log, whatever else happens: the console line is what someone reading a CI
    // artefact will find, and it is the only channel left if the DOM work below throws.
    console.error(`[Rask] boot failed: ${message}`, detail ?? "");

    // Once the app has painted, a later failure belongs to the running app rather than to boot, and the
    // root error boundary owns it — never paint a full-screen failure over a working page.
    //
    // Read from a flag rask.wasm.js sets when it applies a frame, NOT from whether the splash element is
    // still in the document. The morph patches the existing document in place, so that element stays
    // connected after a perfectly good first render; believing otherwise made every WASM journey report
    // a boot failure against an app whose console said "first render applied".
    if (window.__raskPainted) return;
    // First failure wins. A boot failure usually cascades (the throw, then the rejection that
    // follows it, then the never-painted check below), and the first one is the cause.
    if (bootFailureReported) return;
    bootFailureReported = true;
    window.__raskNever?.();

    try {
        const style = document.createElement("style");
        style.textContent = BOOT_ERROR_CSS;
        document.head.appendChild(style);

        const panel = document.createElement("div");
        panel.className = "rask-boot__error";

        const heading = document.createElement("h1");
        heading.textContent = "This app failed to start.";
        panel.appendChild(heading);

        const summary = document.createElement("p");
        summary.textContent = message;
        panel.appendChild(summary);

        if (detail) {
            const pre = document.createElement("pre");
            // textContent, not innerHTML: this string is an exception message, and it can carry
            // anything the runtime put in it.
            pre.textContent = detail;
            panel.appendChild(pre);
        }

        const hint = document.createElement("p");
        hint.className = "rask-boot__error-hint";
        hint.textContent = "The browser console has the full error.";
        panel.appendChild(hint);

        // A prerendered page has no splash: the page itself is on screen, readable and dead, because nothing
        // answers a click until the runtime is up. It said nothing at all when the boot failed, so the failure
        // goes in a bar over the bottom of the page instead, leaving the content readable.
        const surface = boot?.isConnected ? boot : document.body.appendChild(document.createElement("div"));
        // Not .rask-boot: the shell styles that as a full-screen splash, and the page is meant to stay readable.
        if (surface !== boot) surface.className = "rask-boot-bar";
        surface.setAttribute("role", "alert");
        surface.replaceChildren(panel);
        // The stable hook an E2E fixture waits on, so a broken boot fails a test in seconds with a
        // reason attached instead of timing out on a selector that is never going to appear.
        surface.setAttribute("data-rask-boot-error", "");
    } catch (e) {
        console.error("[Rask] boot failed, and rendering the failure also failed", e);
    }
}

function describe(error: unknown): string {
    if (error instanceof Error) return error.stack || `${error.name}: ${error.message}`;
    return String(error);
}

// Exposed before the first await, so a failure inside dotnet.create() can already reach it, and
// so rask.wasm.js and the managed side share this one implementation rather than each growing
// half of one.
window.__raskBootFailed = reportBootFailure;

// A module's top-level await rejects into the unhandled-rejection channel, and the runtime starts
// work of its own that can fail after create() has resolved. Both land here.
globalThis.addEventListener("unhandledrejection", (event: PromiseRejectionEvent) => {
    reportBootFailure("An unhandled error occurred while starting.", describe(event.reason));
});
globalThis.addEventListener("error", (event: ErrorEvent) => {
    // Only script errors carry something worth showing. Resource load errors bubbling from
    // elements have no message on them, and the runtime reports the ones that matter itself.
    if (event.error) reportBootFailure("An unhandled error occurred while starting.", describe(event.error));
});

// Each step names itself, because which one failed is most of the diagnosis: the runtime not
// downloading is a serving problem, a missing export is a build problem, and a throw out of
// runMain is the app's own.
async function step<T>(what: string, run: () => Promise<T>): Promise<T> {
    try {
        return await run();
    } catch (error) {
        reportBootFailure(what, describe(error));
        throw error;
    }
}

// ---------------------------------------------------------------------------
// WHEN to boot.
//
// On a shell, immediately: the runtime is the only thing between the visitor and a page, and every
// millisecond of it is spent looking at a spinner.
//
// On a PRERENDERED page the content is already on screen, and booting immediately is actively wrong.
// A module script runs after parsing and before the first paint, so `dotnet.create()` takes the main
// thread while the browser still has nothing rendered — and then holds it for as long as several
// megabytes of runtime take to instantiate. Measured on rask.sh: a largest-contentful-paint of 37.8s
// whose element was in the served HTML the whole time, 37.4s of it recorded as RENDER DELAY. The page
// was complete and the browser was not allowed to draw it.
//
// So on a prerendered page, wait for the page to finish painting first: `load`, then the browser's word that
// something of the page is on the screen (its first contentful paint), and then for the browser to have nothing else to do. Its files are fetched at low priority.
//
// `load` rather than a single frame, and that is measured rather than assumed. Deferring by one frame
// scores WORSE than not deferring the boot at all: the runtime takes the thread while the stylesheets
// and the webfont are still arriving, so the text's final paint lands behind the boot's long tasks.
// Largest-contentful-paint went 1.2s -> 8.4s and the score 74 -> 49 on exactly that change.
//
// Bounded twice, because "wait for the page to settle" is how a page ends up never becoming
// interactive at all — and every millisecond of this wait is a millisecond the page looks finished and
// answers nothing:
//
//   * A press, typing or the focus moving in boots at once. A visitor who reaches for something has stopped
//     reading. A form he sends meanwhile is kept (EarlySubmit.cs); what the
//     browser does by itself, links, folds, popovers, it does.
//   * A ceiling, so a slow image, or a backgrounded tab, which is never painted, cannot hold
//     interactivity behind it.
// Optional, because this runs at module top level in whatever document the host provides. A real
// browser always has a documentElement; the framework's own script fixture did not, and the throw took
// the whole boot with it — before the failure reporter below could say why.
const PRERENDERED = document.documentElement?.hasAttribute("data-rask-prerendered") === true;

// A group the reader folds on the prerendered page — a native <details>, which folds with no script at all — is theirs.
// The first frame is the same render the prerender wrote and says `open` again, so without a note of the fold the
// takeover unfolded the group the reader had just shut (the docs sidebar did, whenever a click beat the boot). Each
// fold is noted with the `open` the page was served with, from the click on its <summary> — the click runs before the
// browser toggles it, in the same task, so no frame can land in between; the morph keeps the fold unless the render
// says otherwise (rask-owned.ts `keepsOpen`), and rask.wasm.js drops the notes once the first frame is on the page.
if (PRERENDERED) {
    const folds = new WeakMap<Element, boolean>();
    window.__raskFolds = folds;
    document.addEventListener("click", e => {
        const summary = e.target instanceof Element ? e.target.closest("summary") : null;
        const details = summary?.parentElement;
        if (window.__raskFolds !== folds || !details || details.tagName !== "DETAILS"
            || details.querySelector(":scope > summary") !== summary || folds.has(details)) {
            return;
        }
        folds.set(details, details.hasAttribute("open"));
    }, true);
}

// A ceiling for a page that never finishes loading, not a delay: the start waits for the page, however slow its line is.
const BOOT_DEFER_CEILING_MS = 15_000;

// A reader at work on the page, who wants the app now. Capture-phase, so that no handler of the page can swallow it first. Not the wheel, a finger put down or
// the arrow keys: reading is what the page is there for already.
const WORK_EVENTS = ["click", "input", "focusin"] as const;

// Internal, and rask.sh's own: nobody else is told of it. A page in a frame that says `data-rask-rests`, one preview among many on a page, is looked at first. What
// needs no .NET, the overlays, the sidebar, the keys, is there as soon as it is painted; its app starts when the reader goes to work in it, and not before.
function rests(): boolean {
    try {
        return window.frameElement?.hasAttribute("data-rask-rests") === true;
    } catch {
        return false; // another site's frame
    }
}

/** Resolves once the page is painted and the browser idle, or at once as the reader goes to work: whether he waits for the app. */
function whenIdle(): Promise<boolean> {
    return new Promise<boolean>(resolve => {
        let settled = false;
        const go = (isWaitedFor: boolean) => {
            if (settled) return;
            settled = true;
            for (const event of signs) window.removeEventListener(event, work, true);
            resolve(isWaitedFor);
        };
        const work = () => go(true);
        // In a preview the focus moves by itself too, into a dialog that is published open: a key is the reader's.
        const resting = rests(), signs = resting ? ["click", "input", "keydown"] : WORK_EVENTS;
        for (const event of signs) window.addEventListener(event, work, {capture: true});

        if (!resting) setTimeout(() => go(false), BOOT_DEFER_CEILING_MS);

        const idle = () => {
            // What needs no .NET, the overlays, the folds, the keys, is there first. It is asked for again below, and told of there if it can't be had.
            void import('./rask.wasm.js').catch(() => {});
            if (resting) return;
            if (window.requestIdleCallback) window.requestIdleCallback(() => go(false), {timeout: 5_000});
            else setTimeout(() => go(false), 200);
        };
        // Painted when the browser says so: two frames can pass before the first of them is on the screen. Where it doesn't say, two frames are the best guess.
        const afterPaint = () => {
            if (typeof PerformanceObserver !== "function" || !PerformanceObserver.supportedEntryTypes?.includes("paint")) {
                requestAnimationFrame(() => requestAnimationFrame(idle));
                return;
            }
            const painted = new PerformanceObserver(said => {
                if (said.getEntriesByName("first-contentful-paint").length === 0) return;
                painted.disconnect();
                idle();
            });
            painted.observe({type: "paint", buffered: true}); // one painted before `load` is told of too
        };
        if (document.readyState === "complete") afterPaint();
        else window.addEventListener("load", afterPaint, {once: true});
    });
}

// Nothing the page shows waits for the runtime any more: its files give way to whatever the reader does ask for, a picture further down or the next page.
function inTheBackground(type: string, _: string, uri: string, integrity: string): Promise<Response> | null {
    return ["assembly", "dotnetwasm", "globalization"].includes(type) ? fetch(uri, {integrity, cache: "no-cache", priority: "low"}) : null; // else as the SDK asks
}

const isBackground = PRERENDERED && !await whenIdle();


const {dotnet} = await step(
    "The .NET runtime could not be loaded. Check that the _framework assets are being served, "
    + "with the correct application/wasm content type.",
    () => import('./_framework/dotnet.js'));

const runtime = await step(
    "The .NET runtime could not be loaded. Check that the _framework assets are being served, "
    + "with the correct application/wasm content type.",
    () => (isBackground ? dotnet.withResourceLoader(inTheBackground) : dotnet)
        .withApplicationArgumentsFromQuery()
        .withModuleConfig({
            onDownloadResourceProgress: (resourcesLoaded: number, totalResources: number) => {
                // Best-effort UI; never let a progress hiccup break boot.
                try {
                    renderBootProgress(resourcesLoaded, totalResources);
                } catch {
                    // Best-effort UI; a progress hiccup must never break boot.
                }
            }
        })
        .create());
const {getAssemblyExports, runMain} = runtime;

// JSExport Dispatch lives in Rask.Wasm.dll, not the main assembly.
const raskWasmExports = await step(
    "The Rask.Wasm assembly exports could not be read.",
    () => getAssemblyExports("Rask.Wasm"));

const rask = await step(
    "The Rask browser module (rask.wasm.js) could not be loaded.",
    () => import('./rask.wasm.js'));
rask.setExports(raskWasmExports);
// The runtime loads an app's resource assemblies only for the cultures it is asked for (#1325).
rask.setSatelliteLoader((cultures: string[]) => runtime.INTERNAL.loadSatelliteAssemblies(cultures));

await step("The app threw while starting.", () => runMain());

// runMain resolves only once Program.cs's `await host.Run<App>()` has returned, and the first frame
// is pushed synchronously from inside it — so by now a frame has been applied and rask.wasm.js has set
// this flag. Its absence means the app finished starting without ever painting, which is otherwise
// indistinguishable from a hang.
//
// Asked of the render path rather than of the DOM. The obvious-looking test — "is the splash element
// still in the document" — is wrong, because the morph patches the document in place and leaves it
// connected, so it reports a boot failure for every successful boot.
if (!window.__raskPainted) {
    reportBootFailure(
        "The app finished starting but never rendered. Check that Program.cs awaits "
        + "host.Run<App>() and that the app has a route for this URL.");
}
