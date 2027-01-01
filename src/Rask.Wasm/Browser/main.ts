// Rask WASM bootstrap. Boots the .NET runtime and hands the assembly exports
// to rask.wasm.js (which .NET also imports via JSHost.ImportAsync) so click /
// input / submit handlers can dispatch into [JSExport] Dispatch.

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
// So on a prerendered page, wait for the page to finish painting first: `load`, then two rAFs — the
// first fires BEFORE the paint it belongs to, the second after that frame is composited.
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
//   * ANY user input boots at once. A visitor who reaches for something has stopped reading, and a
//     page that looks ready and does nothing is worse than one that took a moment longer to paint.
//   * A ceiling, so a slow image, or a backgrounded tab where rAF never fires, cannot hold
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

// Not a delay — a ceiling on one that normally ends at `load`. It only matters when something on the
// page never finishes, or when the tab is backgrounded and rAF does not fire.
const BOOT_DEFER_CEILING_MS = 2000;

// Capture-phase so a handler on the page cannot swallow the signal before it is seen.
const INPUT_EVENTS = ["pointerdown", "keydown", "touchstart", "wheel"] as const;

// Internal, and rask.sh's own: nobody else is told of it. A page in a frame that says `data-rask-rests`, a preview beside others, is looked at first. What needs
// no .NET, the overlays, the sidebar, the keys, is there as soon as it is painted; its app starts when the reader goes to work in it.
function rests(): boolean {
    try {
        return window.frameElement?.hasAttribute("data-rask-rests") === true;
    } catch {
        return false; // another site's frame
    }
}

// A press, a key, or the focus moving in. Not the wheel or a finger put down: both pass over a frame on the way down the page.
const REST_EVENTS = ["click", "keydown", "focusin"] as const;

// Until the app is up a form has nobody to take it, and the browser would send it by itself: to this address, with what was typed, a password too, written into it.
if (PRERENDERED) {
    window.addEventListener("submit", e => {
        if (!window.__raskPainted && e.target instanceof Element && e.target.hasAttribute("data-rask-on-submit")) {
            e.preventDefault();
            e.stopImmediatePropagation();
        }
    }, true);
}

function whenPainted(): Promise<void> {
    return new Promise<void>(resolve => {
        let settled = false;
        const resting = rests();
        const signs = resting ? REST_EVENTS : INPUT_EVENTS;
        const go = () => {
            if (settled) return;
            settled = true;
            for (const event of signs) window.removeEventListener(event, go, true);
            resolve();
        };

        // Any sign of a visitor wanting the app, before anything else.
        for (const event of signs) window.addEventListener(event, go, {capture: true, once: true});

        if (resting) {
            // Fetched again by the start, and told of there if it can't be had.
            window.addEventListener("load", () => void import('./rask.wasm.js').catch(() => {}), {once: true});
            return;
        }

        // The ceiling, for a page that never finishes loading or a tab that never gets a frame.
        setTimeout(go, BOOT_DEFER_CEILING_MS);

        const afterPaint = () => requestAnimationFrame(() => requestAnimationFrame(() => go()));

        if (document.readyState === "complete") afterPaint();
        else window.addEventListener("load", afterPaint, {once: true});
    });
}

// A page finished as it was written: nothing in it hears a press, reads data or runs code of its own, so the app would draw it again as it is, and the runtime
// is not even asked for. What the browser does by itself, the overlays, the copy buttons, the keys, is the browser module's, and that comes. The publish decides
// it, page by page (StillPage), and says how many there are. Its links load the page they name.
const STILL = document.documentElement?.hasAttribute("data-rask-still") === true;

if (PRERENDERED) await whenPainted();

if (STILL) {
    const browser = await step(
        "The Rask browser module (rask.wasm.js) could not be loaded.",
        () => import('./rask.wasm.js'));
    browser.still();
} else {
    await start();
}

async function start(): Promise<void> {
    const {dotnet} = await step(
        "The .NET runtime could not be loaded. Check that the _framework assets are being served, "
        + "with the correct application/wasm content type.",
        () => import('./_framework/dotnet.js'));

    const runtime = await step(
        "The .NET runtime could not be loaded. Check that the _framework assets are being served, "
        + "with the correct application/wasm content type.",
        () => dotnet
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
}
