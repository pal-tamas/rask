// Rask WASM client runtime — ES module.
// .NET imports this via JSHost.ImportAsync("rask", "./rask.wasm.js") and calls the
// exported functions through [JSImport(name, "rask")] declarations.

// What this host needs from the shared modules. Each of these used to arrive by being pasted into
// the same scope at a `// @@RASK_*@@` marker, in an order the build had to get right and nothing
// checked; they are now an import list the compiler verifies.
//
// The framework's own browser shims (rask-api, browser/globals, rask-wasm-api) are imported for their side
// effects: each publishes a `window.__rask*` namespace that .NET reaches by dotted name, so there is
// nothing to bind here.
import "../../Rask.Core/Resources/rask-page-proof.js";
import { applyDiff, applyFrameInvokes, type DiffOp } from "../../Rask.Core/Resources/rask-dom.js";
import {
    closestFrom,
    morph,
} from "../../Rask.Core/Resources/rask-morph.js";
import { changeFrame, changeSent, sendTypedFirst, waitsForAction } from "../../Rask.Core/Resources/rask-input.js";
import {
    preloadNewHeadStylesheets,
    waitForUnappliedHeadCss,
} from "../../Rask.Core/Resources/rask-scoped.js";
import { raskReadFileChunk, raskRegisterFiles } from "../../Rask.Core/Resources/rask-files.js";
import { beginUpload } from "../../Rask.Core/Resources/rask-upload.js";
import { waitOn } from "../../Rask.Core/Resources/rask-progress.js";
import { backOrForward, installRouteAnnouncer, navigationShown } from "../../Rask.Core/Resources/rask-route-focus.js";
import { submitAnswered, watchSubmit } from "../../Rask.Core/Resources/rask-first-invalid.js";
// A deleted row hands its focus to the one beside it (rask-row-focus.ts).
import "../../Rask.Core/Resources/rask-row-focus.js";
import { showDevError, showHotReloadPill } from "../../Rask.Core/Resources/rask-dev.js";
import { createInvokeGate } from "../../Rask.Core/Resources/rask-head-assets.js";
import { setHost } from "../../Rask.Core/Resources/rask-host.js";
import { eventBatch, isHandlerEvent, pageApplied } from "../../Rask.Core/Resources/rask-batch.js";
import {
    beginLoading,
    endLoading,
    fieldTarget,
    loadingTarget,
} from "../../Rask.Core/Resources/rask-loading.js";
import { holdForm, isSubmitting, releaseForm, repeatsGesture, watchGestures } from "../../Rask.Core/Resources/rask-submitting.js";

import "../../Rask.Core/Resources/rask-api.js";
import { tellFailedImages } from "../../Rask.Core/Resources/rask-events.js";
// Says `data-rask-offline` on <html> while the browser is offline (rask-offline.ts).
import "../../Rask.Core/Resources/rask-offline.js";
import { loadHooksOnDemand } from "../../Rask.Core/Resources/rask-hook-loader.js";
import { pressed, watchPresses } from "../../Rask.Core/Resources/rask-press.js";
import { busy, busyUntil } from "../../Rask.Core/Resources/rask-busy.js";
import { letFormsGo, mayLeave } from "../../Rask.Core/Resources/rask-owned.js";
import { awaiting, tell } from "../../Rask.Core/Resources/rask-owned.js";
import { raskDomPayload } from "../../Rask.Core/Resources/rask-dom-payload.js";
import { handlerClick, inAppUrl, navLinkClick } from "../../Rask.Core/Resources/rask-clicks.js";
import { addressShown, onlyFragmentMoved, writeEntry } from "../../Rask.Core/Resources/rask-fragment.js";
import { namesItsQuestion, submitConfirmed } from "../../Rask.Core/Resources/rask-confirm.js";
import {
    createJSObjectReference,
    disposeJSObjectReferenceById,
    invokeJs,
} from "../../Rask.Core/Resources/rask-js-invoke.js";
import "./rask-wasm-api.js";
import { watchUser } from "./rask-wasm-auth.js";
import { tellIfHidden } from "../../Rask.Core/Resources/rask-visibility.js";

let dotnetExports: RaskWasmExports | null = null;
let root: HTMLElement | null = null;
let basePath: string | null = null;

// Serializes render application across payloads. A navigation diff/full reply may defer
// its body swap until the new page's scoped CSS applies (waitForUnappliedHeadCss /
// preloadNewHeadStylesheets), opening a microtask/timer gap during which .NET could
// deliver the next render. Both
// the diff and full-HTML paths chain through this tail promise so a deferred body
// always commits before the following payload's ops — paths in a later diff are
// computed against the render this one produces, so they must not be applied first.
let _renderQueue: Promise<unknown> = Promise.resolve();

// The page is busy until the app has put its first frame on it (rask-busy.ts): a prerendered page looks ready long
// before .NET has taken it over. main.js marks it before this module loads; this hold takes the mark over.
let booting: (() => void) | null = busy();

// Puts a frame's render in line. The page is busy from the moment .NET hands the frame over until its render is on
// the page, a body held for its stylesheet included.
//
// The render's own promise (a body held for its stylesheet) is handed back to the queue, which waits for it: a frame
// handed over while the one before still waited used to run at once, against the page before it — and the frame
// before then morphed over it, so what the later one drew never reached the page (#1348).
function enqueueRender(apply: () => unknown): void {
    const release = busy();
    const run = function (): unknown {
        // Not while the reader presses a button: it would move from under the pointer (rask-press.ts).
        const press = pressed();
        if (press) return press.then(run);
        let applied: unknown;
        try {
            applied = apply();
        } catch (e) {
            release();
            throw e;
        }
        busyUntil(applied, release);
        return applied;
    };
    _renderQueue = _renderQueue.then(run, function (e) {
        reportQueuedRenderFailure(e);
        return run();
    });
}

// The "#fragment" of an intercepted nav-link click. The fragment never leaves the
// browser (the navigate message carries only path+query, and the history url has no
// hash), so we stash it here on click and consume it when the matching push reply
// commits — scroll to that anchor, else to the top. Cleared on consume.
let _pendingScrollHash = "";

// Parks a first-render Rask.X invoke until the head's assets have settled and window.Rask.X exists
// (rask-head-assets, shared with the server runtime).
const invokeGate = createInvokeGate<RaskPendingInvoke>(
    c => c.identifier,
    c => dispatchUnparked(c.taskId, c.identifier, c.argsJson, c.resultType, c.targetInstanceId));

// Read once from <base href> (or the page URL if no <base> is set) so the
// runtime can host under a sub-path like /Rask/ on GitHub Pages without the
// .NET side ever seeing the prefix. Resolves to the directory portion so a
// page URL like /index.html yields "/" (not "/index.html/").
export function getBasePath() {
    if (basePath !== null) return basePath;

    // Read the <base href> ELEMENT, not document.baseURI. With no <base> present, baseURI is the
    // current document's own URL, so a page at /realtime/BTC yields a bogus "/realtime/" base that
    // breaks every asset URL, the seeded route, and getBaseAddress below.
    //
    // A shell with <base href="/"> never hit this, since baseURI then equals that element's href; a
    // page served without one does. The Server runtime's own getBasePath carries the same fix.
    const baseEl = document.querySelector<HTMLBaseElement>("base[href]");
    if (!baseEl) {
        basePath = "/";
        return basePath;
    }

    const p = new URL(baseEl.href, location.href).pathname;
    const last = p.lastIndexOf("/");
    basePath = last < 0 ? "/" : p.slice(0, last + 1);
    return basePath;
}

function stripBase(pathname: string): string {
    const b = getBasePath();
    if (b === "/" || !pathname) return pathname;
    if (pathname === b.slice(0, -1) || pathname === b) return "/";
    return pathname.startsWith(b) ? "/" + pathname.slice(b.length) : pathname;
}

function prependBase(url: string): string {
    const b = getBasePath();
    if (b === "/" || typeof url !== "string" || !url.startsWith("/") || url.startsWith(b)) return url;
    return b + url.slice(1);
}

// The runtime's own satellite loader, handed over by main.js beside the exports. dotnet.js fetches an app's
// resource assemblies (Messages/X.hu.resx -> hu/App.resources.wasm) only when asked for a culture: without this a
// WASM app's own resources were never found, and every reader read the neutral ones.
let satelliteLoader: ((cultures: string[]) => Promise<void>) | null = null;

export function setSatelliteLoader(load: (cultures: string[]) => Promise<void>): void {
    satelliteLoader = load;
}

// Asked by .NET (JSInterop.LoadSatellites) for the cultures it is about to read in. A culture the app ships no
// resources for is skipped by the runtime itself.
export function loadSatellites(cultures: string[]): Promise<void> {
    return satelliteLoader ? satelliteLoader(cultures) : Promise.resolve();
}

// Called from main.js once `getAssemblyExports` is available so the JS event
// handlers below can dispatch into .NET via the JSExport surface.
export function setExports(exports: RaskWasmExports): void {
    dotnetExports = exports;
    root = document.querySelector("[data-rask-root]") || document.body;
    const ok = !!(exports && exports.Rask && exports.Rask.Wasm
        && exports.Rask.Wasm.JSInterop && typeof exports.Rask.Wasm.JSInterop.Dispatch === "function");
    // Report the boot only when it went wrong. A success line here is one per session and told nobody
    // anything; an unreachable Dispatch is a dead app, and without this the first symptom is a click
    // that silently does nothing.
    if (!ok) {
        console.error("[Rask] setExports: the .NET Dispatch export is unreachable — no event will "
            + "reach the app. Exports:", exports);
        // And say so on the page. An app whose Dispatch is unreachable boots, paints, and then
        // ignores every click, which reads as a UI bug rather than as the build problem it is.
        bootFailed("The app's .NET event dispatcher is unreachable, so nothing on the page will "
            + "respond. This usually means Rask.Wasm.dll was trimmed away or failed to load.");
    }
    // Initial sweep for Head-declared external assets emitted by the browser's
    // index.html (and any subsequent applyRender will re-sweep so morph-added
    // assets get picked up too — see applyDom in handle()).
    invokeGate.scanHeadAssets(true);
    // An app booted in a background tab: what it polls waits until the reader looks (rask-visibility.ts).
    tellIfHidden();

    // Let registered IHostedServices drain when the page really goes away — the browser's nearest
    // thing to SIGTERM. `pagehide` rather than `beforeunload` because it also fires on mobile, where
    // a tab is far likelier to be discarded than closed.
    //
    // `event.persisted` is the whole reason this isn't a one-liner: it means the page is going into
    // the back/forward cache and can be restored, still running, with its services still needed.
    // Stopping them there would leave a restored page with dead background work and no way to notice.
    // Not registered with `once`, so a bfcache round-trip still gets drained on the eventual real
    // teardown; StopAsync is idempotent, so a double fire is harmless.
    window.addEventListener("pagehide", (event) => {
        if (event.persisted) return;
        try {
            exports?.Rask?.Wasm?.JSInterop?.StopHostedServices?.();
        } catch (e) {
            // Nothing useful can be done while the page is unloading, and throwing here would take
            // the rest of the browser's teardown with it.
            console.warn("[Rask] pagehide: stopping hosted services failed", e);
        }
    });
}

// Called by .NET (via [JSImport]) for both the initial paint and subsequent
// background re-renders. `payload` is a MemoryView — a zero-copy view over the
// UTF-8 JSON frame in the C# write buffer (built via LivePayload.BuildPayloadUtf8WithRoot,
// same shape as the WS frame the server emits). `.slice()` materialises a Uint8Array
// copy on the JS side (the one unavoidable copy, replacing the prior per-frame byte[]
// the C# side used to allocate); TextDecoder + JSON.parse then run on that. `.slice()`
// is also valid on a Uint8Array, so this stays correct if ever called with one directly.
// The parameter's type is the one C# states (rask-interop.generated.d.ts).
const _payloadDecoder = new TextDecoder("utf-8");

export function applyRender(payload: RaskMemoryView): void {
    if (!payload || payload.length === 0) return;
    let reply;
    try {
        reply = JSON.parse(_payloadDecoder.decode(payload.slice()));
    } catch (e) {
        console.error("[Rask] applyRender: malformed payload", e);
        // Dropping a frame mid-session loses one update; dropping the FIRST one means the document
        // is never morphed and the boot screen stays up for ever. bootFailed decides which of the
        // two this is — it does nothing once the app has painted.
        bootFailed("The first frame from the app could not be read.", String(e));
        return;
    }
    // The byte count, not the view: `payload` is a transient MemoryView over the .NET write buffer.
    const devtools = window.__raskDevtoolsHook;
    if (devtools) devtools.recv(reply, payload.byteLength);
    handle(reply);
}

/**
 * Report a failure that leaves the app unusable, to whatever surface the shell's bootstrap
 * installed. main.js owns the rendering (it is loaded by every shell, including ones written
 * before this existed, and it is reachable even when this module is not); this is the seam the
 * rest of the framework — and .NET, via the `bootFailed` JSImport — reaches it through.
 *
 * A no-op when the page has already painted, and when a shell has no bootstrap of ours at all.
 */
export function bootFailed(message: string, detail?: string | null): void {
    // .NET passes a missing detail as null, which is not the shell's `undefined`.
    const report = window.__raskBootFailed;
    if (typeof report === "function") report(message, detail ?? undefined);
    else console.error(`[Rask] boot failed: ${message}`, detail ?? "");
}

// Dev-only. Called from .NET (WasmHotReloadBridge) once the hot-reload coordinator has finished
// applying an update and every open session has repainted — the WASM analogue of the Server's
// {"type":"hotReload","status":"applied"} frame. Purely an indicator: the DOM was already updated by
// the repaint that preceded this call, so it must not touch the tree.
export function hotReloadApplied() {
    showHotReloadPill();
}

// The [JSImport] on the .NET side binds to this module export, so the export has to be declared here (an ES
// module cannot re-export a spliced-in function declaration by name from an inner scope). The registry and
// the read itself are shared.
export function readFileChunk(ref: string, offset: number, length: number): Promise<Uint8Array> {
    return raskReadFileChunk(ref, offset, length);
}

function registerFiles(inputEl: HTMLInputElement | null, files: FileList) {
    return raskRegisterFiles(inputEl, files);
}

function triggerDownload(download: RaskFrameReply["download"]): void {
    if (!download || typeof download.filename !== "string") return;
    let bytes;
    if (typeof download.token === "string" && download.token.length > 0
        && dotnetExports && dotnetExports.Rask && dotnetExports.Rask.Wasm
        && dotnetExports.Rask.Wasm.JSInterop
        && typeof dotnetExports.Rask.Wasm.JSInterop.PullDownload === "function") {
        // Token-pull path: bytes live in .NET, JSExport returns them directly as a Uint8Array.
        // No base64 inflation, no decode loop — render payload only carried the token string.
        bytes = dotnetExports.Rask.Wasm.JSInterop.PullDownload(download.token!);
    }
    if (!bytes || bytes.length === 0) return;
    const blob = new Blob([bytes as BlobPart], {type: download.contentType || "application/octet-stream"});
    const url = URL.createObjectURL(blob);
    const a = document.createElement("a");
    a.href = url;
    a.download = download.filename ?? "";
    a.style.display = "none";
    document.body.appendChild(a);
    a.click();
    setTimeout(() => {
        try {
            document.body.removeChild(a);
        } catch {
            // Already detached — the click may have navigated away.
        }
        URL.revokeObjectURL(url);
    }, 0);
}

export function getLocation() {
    return stripBase(location.pathname) + location.search;
}

// The visitor's language signals, read in one synchronous call so the culture is settled before the
// first render rather than corrected in a second frame.
//
// No regex literals in here on purpose: this file is spliced and minified by RaskMinifyJs, whose
// tokenizer does not reliably distinguish a regex literal from division. Plain string work is not
// worth a mis-parse that would only show up in a published bundle.
// The cookie and the query key are the app's RaskCultureOptions.CookieName and QueryKey.
export function getCultureSignals(cookieName: string, queryKey: string) {
    let cookie = null;
    try {
        const parts = document.cookie ? document.cookie.split("; ") : [];
        const prefix = cookieName + "=";
        for (let i = 0; i < parts.length; i++) {
            if (parts[i].indexOf(prefix) === 0) {
                cookie = decodeURIComponent(parts[i].slice(prefix.length));
                break;
            }
        }
    } catch (e) {
        // A document with cookies disabled throws on access rather than answering empty.
    }
    let query = null;
    try {
        query = new URLSearchParams(location.search).get(queryKey);
    } catch (e) {
    }
    return JSON.stringify({
        query: query,
        cookie: cookie,
        languages: (navigator.languages && navigator.languages.length)
            ? Array.prototype.slice.call(navigator.languages)
            : (navigator.language ? [navigator.language] : []),
    });
}

export function getBaseAddress() {
    // The app root (origin + base path), NOT document.baseURI. document.baseURI reflects the
    // *current* SPA route once the app has navigated (the <base> element is not in the live DOM
    // after boot), so reading it here would bake whatever route happened to be active when the
    // singleton HttpClient was first resolved into its BaseAddress — e.g. a fetch of
    // "data/posts-1.json" from a two-segment route like /guides/elements would resolve against
    // /guides/ and 404. getBasePath() is cached from the boot-time <base href> (carrying any
    // sub-path) and is route-independent, so the base stays the app root for the app's lifetime.
    return new URL(getBasePath(), location.origin).href;
}

export function pushHistory(url: string, replace: boolean): void {
    const target = prependBase(url);
    if (replace) window.history.replaceState({rask: true}, "", target);
    else window.history.pushState({rask: true}, "", target);
}

// Go.Out: a page of this site the app does not render, loaded as a page. Its address is used as written, and only
// ever on this origin. The app sent the reader there, as a handler's Go.To does, so the unsaved-changes guard is
// not asked. `replace`: the page that sent the reader on is not a place to go back to.
export function leaveTo(url: string, replace: boolean): void {
    const target = new URL(url, location.origin);
    if (target.origin !== location.origin) return;
    // A form that no longer says it is guarded guards nothing (rask-hooks/leave.ts).
    letFormsGo();
    if (replace) location.replace(target.href); else location.assign(target.href);
}

function inRoot(el: Node | null): boolean {
    return !!root && !!el && root.contains(el);
}

function applyHistory(history: RaskFrameReply["history"]): void {
    if (!history || typeof history.url !== "string") return;
    writeEntry(prependBase(history.url), history.action === "replace", _pendingScrollHash);
}

// Reset scroll on forward navigation only (history.action "push" — a nav-link click
// or Navigator.Navigate). "replace" (Back/Forward popstate, SetQuery, auth redirect)
// is left to the browser's native scroll restoration. When the intercepted link
// carried a "#fragment" matching an element, scroll there instead of the top.
// Call this only after the new body has committed so the anchor target exists.
function applyNavScroll(history: RaskFrameReply["history"]): void {
    // The fragment is a forward navigation's only: one that replaced its entry leaves the scroll to the browser.
    const hash = history && history.action !== "replace" ? _pendingScrollHash : "";
    _pendingScrollHash = "";
    // Scroll to the top or the link's fragment, focus into the new page and announce it — the Server host's
    // navigation, from the same module (rask-route-focus.ts).
    navigationShown(history, hash);
}

function handle(reply: RaskFrameReply | null): void {
    if (!reply || typeof reply !== "object") return;
    // The app has painted. Set HERE, by the code that actually does it, because it is the only place
    // that knows: the morph patches the existing document in place rather than replacing it, so the
    // splash element main.js captured at import time is still connected afterwards and DOM state cannot
    // be read as "did we render". Inferring it from that element instead is what made every WASM journey
    // report a boot failure over an app that had rendered perfectly well.
    window.__raskPainted = true;
    // And the page is no longer merely prerendered. A prerendered document is served as real HTML, so
    // its controls are present and look clickable from the first paint — but no handler is attached
    // until the bundle downloads, starts and takes over, and anything clicked in that window is
    // silently lost. The window is short on a fast connection and seconds on a slow one, and it is
    // worst exactly where prerendering is most valuable: a first-time visitor on mobile data.
    //
    // `data-rask-prerendered` is on <html> from the moment the pass writes the page, so an app can
    // style the not-yet-live state — a cursor, a dimmed control, `inert` — with no script of its own,
    // and this is where that state ends. Cleared HERE for the same reason __raskPainted is set here:
    // it is the one place both render paths pass through. Doing it in the full-frame path alone would
    // look right and be wrong twice over — a diff-mode first frame never morphs, and the morph that
    // does happen removes the attribute as a side effect of replacing <html>'s attributes, which is
    // not the same as clearing it and would not survive an app that re-adds it. (#973)
    document.documentElement?.removeAttribute("data-rask-prerendered");
    // A development fault the app survived, riding the render payload (see the Server runtime for why
    // it is a field rather than a frame). Applied before either render path: the panel is a sibling of
    // the app, so it must not wait on the render queue.
    if (reply.devError) showDevError(reply.devError);
    // Diff-mode payload: apply ops directly against the live DOM. Both paths chain
    // through _renderQueue so a diff that defers its body for a CSS load can't be
    // overtaken by the next payload (see _renderQueue).
    if (reply.kind === "diff" && Array.isArray(reply.ops)) {
        enqueueRender(() => applyDiffReply(reply));
    } else {
        enqueueRender(() => applyFullReply(reply));
    }
    // The first frame is in line, and holds the page busy until it is on it: the boot is over.
    if (booting) {
        booting();
        booting = null;
        // The folds the reader made on the prerendered page (main.ts) have had their frame: from here on the runtime hears
        // every toggle itself.
        _renderQueue.then(dropEarlyFolds, dropEarlyFolds);
        // And what was typed and sent before it: only now do the forms name handlers of this app's (EarlySubmit.cs).
        const early = () => window.__raskEarly?.();
        _renderQueue.then(early, early);
        // What an image's `error` was dropped for, with no .NET there to hear it, is said again.
        const failed = () => tellFailedImages(true);
        _renderQueue.then(failed, failed);
    }
}

function dropEarlyFolds(): void {
    delete window.__raskFolds;
}

// The render queue deliberately carries on after a failed frame — one bad payload must not wedge
// every later one — but the rejection used to be discarded, so a throw inside applyDiff or morph
// left no trace anywhere: no console error, no page error, nothing for a developer to go on. Report
// it and still apply the next frame.
function reportQueuedRenderFailure(error: unknown): void {
    console.error("[Rask] a queued render failed; the next frame was applied anyway", error);
}

// Per-invoke executor for the shared applyFrameInvokes loop (rask-dom.js). A frame's jsInvokes run
// AFTER applyDiff/morph patched the DOM — so a queued OnRenderedAsync focus acts on the committed
// DOM (e.g. a <dialog> that just gained its `open` attribute), the same post-commit ordering the
// Server has. beginInvokeJS runs the call and returns its result via the endInvokeJSResult JSExport.
function dispatchWasmInvoke(inv: RaskFrameJsInvoke): void {
    beginInvokeJS(
        String(inv.id),
        inv.identifier,
        typeof inv.argsJson === "string" ? inv.argsJson : null,
        typeof inv.resultType === "number" ? inv.resultType : 0,
        typeof inv.targetInstanceId === "number" ? String(inv.targetInstanceId) : "0");
}

function applyDiffReply(reply: RaskFrameReply): unknown {
    // The head isn't in the diff frame stream (user Head contributions are collected +
    // spliced render-side), so a head change rides the payload as a <head> fragment.
    // Morph it into document.head FIRST — keyed reconciliation (data-rask-key) keeps
    // unchanged scoped-CSS links, and morph skips data-rask-managed boot bundles so they
    // survive. When the new page adds a not-yet-cached scoped stylesheet, defer the body
    // ops until it loads so the swapped body never paints unstyled (FOUC).
    const applyBody = () => {
        const devtools = window.__raskDevtoolsHook;
        const startedAt = devtools ? performance.now() : 0;
        pageApplied(reply);
        applyDiff((reply.ops ?? []) as DiffOp[], Array.isArray(reply.names) ? reply.names : undefined);
        if (devtools) devtools.commit(reply, startedAt);
        applyHistory(reply.history);
        applyNavScroll(reply.history);
        // A diff can insert Head-declared external <script>/<link> and scoped-JS tags
        // (keyed InsertSubtree). Track them so their load events feed the Rask.* invoke
        // gate, then drain anything now unblocked — the full-HTML morph path does the same.
        invokeGate.scanHeadAssets();
        invokeGate.drain();
        applyFrameInvokes(reply, dispatchWasmInvoke);
        if (typeof window.raskAfterMorph === "function") window.raskAfterMorph();
    };
    if (typeof reply.head === "string") {
        const freshHead = new DOMParser().parseFromString(reply.head, "text/html").head;
        if (freshHead) {
            morph(document.head, freshHead);
            const wait = waitForUnappliedHeadCss();
            if (wait) return wait.then(() => window.__raskVt.run(applyBody));
        }
    }
    return window.__raskVt.run(applyBody);
}

function applyFullReply(reply: RaskFrameReply): unknown {
    let freshHtml = null;
    if (typeof reply.html === "string" && reply.html.length > 0) {
        const doc = new DOMParser().parseFromString(reply.html, "text/html");
        // Morph the whole <html> element so head changes (title, stylesheet links,
        // scoped-css link) propagate too — a full frame carries the whole document,
        // not just <body>, and <head> is where those changes are. Note the cost: the
        // morph removes any attribute the rendered <html> does not carry, so anything
        // a pre-boot script stamps on document.documentElement (a theme attribute, say)
        // must be re-applied from window.raskAfterMorph below. The bootstrap
        // <script src="main.js"> in the original
        // index.html may get removed by morph if the App's body doesn't include
        // an equivalent; that's harmless because the module is already running.
        freshHtml = doc.documentElement;
    }
    // All post-morph work (history push, scoped CSS/JS apply, scoped-JS dispatch,
    // raskAfterMorph hook) runs inside the applyDom callback so dispatch reads the
    // freshly-morphed DOM rather than the pre-morph one.
    const applyDom = () => {
        if (freshHtml) {
            const devtools = window.__raskDevtoolsHook;
            const startedAt = devtools ? performance.now() : 0;
            pageApplied(reply);
            morph(document.documentElement, freshHtml);
            if (devtools) devtools.commit(reply, startedAt);
            root = document.querySelector("[data-rask-root]") || document.body;
            // Pick up any newly-inserted Head-declared external assets so
            // their load events feed into the Rask.* invoke gate.
            invokeGate.scanHeadAssets();
        }
        applyHistory(reply.history);
        // Cross-route navigation in WASM commits via this full-HTML morph (not the
        // diff path), so the scroll reset / fragment scroll must run here too — the
        // new body has just committed, so the anchor target exists.
        applyNavScroll(reply.history);
        // Scoped CSS/JS arrives in the morphed HTML as
        // <link href="/_rask/a/{hash}.css"> / <script src="/_rask/a/{hash}.js" defer>
        // tags — no payload-side cssText/jsText injection. Browser handles load
        // semantics via standard <link>/<script> lifecycle.
        applyFrameInvokes(reply, dispatchWasmInvoke);
        if (typeof window.raskAfterMorph === "function") window.raskAfterMorph();
        if (reply.download) triggerDownload(reply.download);
    };
    // FOUC guard: preload any new scoped stylesheet the incoming document adds so the morph
    // paints the styled body only once its sheet has applied (see preloadNewHeadStylesheets).
    // Returns null — and we commit synchronously, at today's timing — when the render mounts
    // no new scoped CSS.
    if (freshHtml) {
        const wait = preloadNewHeadStylesheets(freshHtml);
        if (wait) return wait.then(() => window.__raskVt.run(applyDom));
    }
    return window.__raskVt.run(applyDom);
}

// Cached at module scope: TextEncoder construction is cheap but not free, and a
// steady-typing user fires `send` ~60×/sec via the rAF input-coalescing path.
const _sendEncoder = new TextEncoder();

// The events one task produces cross into .NET as one call (rask-batch.ts), answered with a single render.
// Anything else goes at once, behind what was waiting, so nothing overtakes an earlier event.
const events = eventBatch(dispatch);

// Whether the browser still carries the user the page is drawn for (rask-wasm-auth.ts): what the reader does waits
// while that is in doubt, and is dropped when the answer is somebody else, or nobody.
const userWatch = watchUser(() => {
    const ask = dotnetExports?.Rask?.Wasm?.JSInterop?.AskWho;
    return ask ? () => ask() : undefined;
});

function send(payload: unknown): Promise<void> {
    // What the reader typed or chose and has not been sent goes first, whatever this is: a click, a submit,
    // a key, a navigation, an event a behaviour hook raised (rask-input.ts). It joins the call this event
    // crosses into .NET in, ahead of it.
    sendTypedFirst(payload);
    // A field whose value is leaving waits on its answer as a pressed button does (rask-loading.ts).
    const ticket = beginLoading(fieldTarget(payload), null, false);
    // What the hooks wait on (rask-owned.ts): a handler event or a navigation, until its page is whole.
    const done = isHandlerEvent(payload) || isNavigation(payload) ? awaiting() : null;
    // And the top bar says so if the answer takes a while (rask-progress.ts) — rarely, as .NET is in this tab.
    const progress = done ? waitOn() : null;
    const answered = userWatch.leave(() => leave(payload));
    if (ticket || done) {
        answered.then(settled).finally(() => {
            endLoading(ticket);
            if (done) done();
            if (progress) progress();
        });
    }
    return answered;
}

function isNavigation(payload: unknown): boolean {
    return (payload as {type?: unknown} | null)?.type === "navigate";
}

function leave(payload: unknown): Promise<void> {
    if (isHandlerEvent(payload)) {
        // An event from before .NET exists is dropped NOW, not held for a task in which it might arrive:
        // its id is the prerendered page's, and the live page's may name another handler (#973).
        return dotnetExports ? events.add(payload) : dispatch(payload);
    }
    events.flush();
    return dispatch(payload);
}

async function dispatch(payload: unknown): Promise<void> {
    // Deliberately not traced. `payload` carries the event's value — everything the user types — and
    // this runs ~60×/sec via the rAF coalescing path, so a log here writes form input to the console
    // of every production build. Debug a dispatch with a breakpoint, not by shipping one.
    if (!dotnetExports) {
        console.warn("[Rask] send: dotnetExports not set");
        return;
    }
    if (!dotnetExports.Rask || !dotnetExports.Rask.Wasm || !dotnetExports.Rask.Wasm.JSInterop) {
        console.error("[Rask] send: Dispatch path missing on exports", dotnetExports);
        return;
    }
    try {
        // Dispatch now marshals the request as a byte[] (cuts the per-event UTF-16 string
        // copy across the JS/.NET boundary that the prior string signature forced) and
        // .NET pushes the response back through the existing applyRender JSImport — the
        // JSExport generator doesn't support Task<byte[]> return types. JS just awaits
        // completion; the morph happens via the applyRender callback path.
        const requestBytes = _sendEncoder.encode(JSON.stringify(payload));
        const devtools = window.__raskDevtoolsHook;
        if (devtools) devtools.send(payload, requestBytes.length);
        await dotnetExports!.Rask!.Wasm!.JSInterop!.Dispatch!(requestBytes);
    } catch (e) {
        console.error("Rask: dispatch failed", e);
    }
}

// When the page a dispatch answered with is whole. A handler's render waits a moment for the reads it started
// and is shown without them when they are slow; `send`'s promise ends with that paint, and this one with theirs —
// so a pressed control, and whatever it dims, stays busy until the rows are there. An app built before the
// export existed is whole at once.
async function settled(): Promise<void> {
    try {
        await dotnetExports?.Rask?.Wasm?.JSInterop?.ReadsSettled?.();
    } catch (e) {
        console.error("Rask: waiting for the page's reads failed", e);
    }
}

// Install the host contract before anything can dispatch. Both are hoisted function declarations,
// so this runs before the listeners below are bound.
//
// `send` answers with a promise where the Server host's answers with nothing: the promise is this host
// saying when .NET has handled the event and its render is on the page (rask-host.ts).
//
// Not optional and not merely tidy: the shared modules call send/inRoot through this indirection,
// and rask-host.ts's default throws rather than silently dropping events. Leaving the import
// unreferenced would additionally let esbuild elide rask-host.ts from the bundle.
setHost({send, inRoot});

// The behaviour hooks are a script of their own beside this module, loaded when the page first asks for one
// (rask-hook-loader.ts).
//
// A module that was not loaded from a place (the script fixtures import this bundle by path, into a script with no URL of its own)
// has no "beside": there is nothing to load the hooks from, and nothing is watched for.
function hooksUrl(): string | null {
    try {
        return new URL("./rask-hooks.js", import.meta.url).href;
    } catch (e) {
        return null;
    }
}

const hooks = hooksUrl();
if (hooks) {
    loadHooksOnDemand(hooks);
}

// And the same two facts again, on a global, for modules that are NOT in this bundle.
//
// setHost above is an intra-bundle contract: a shared module imports `send` from rask-host.ts and
// the bundler resolves it. Front-end code fetched by the browser from its own URL, as its own module
// graph, has no import path to reach that binding at all.
//
// It must not open a channel of its own either. On this host that would mean an HTTP round trip to
// a server that may not exist, when the handler it wants is already in this tab's .NET runtime.
// Going through this bridge keeps its events a direct JSExport call, exactly like a DOM handler's.
globalThis.__raskHost = globalThis.__raskHost || {};
globalThis.__raskHost.send = send;
globalThis.__raskHost.navigate = (href: string, replace?: boolean) => {
    const url = inAppUrl(href);
    if (url) navigate(url, replace === true);
    else console.error(`[Rask] navigate: "${href}" is not a URL of this app, so nothing navigated.`);
};

// The polite live region a navigation's page is announced through (rask-route-focus.ts).
installRouteAnnouncer();

document.addEventListener("click", (e) => {
    const url = navLinkClick(e);
    if (url) navigate(url, false);
});

// A page that never starts the app (main.ts): its links load the page they name, which is there, and the history is the browser's.
let isStill = false;

/** Called by main.js in place of the app's start, on a page finished as it was written: it is on, and nothing waits for a first frame. */
export function still(): void {
    isStill = true;
    window.__raskPainted = true;
    // As the app's first frame does: read, then taken out, so that a link to "#section" is this page's and not that of the address <base> names.
    getBasePath();
    root = document.body;
    const manifest = document.querySelector("script[data-rask-manifest]")?.textContent;
    if (manifest) window.__raskPwa?.applyManifest(manifest);
    document.querySelector("base")?.remove();
    document.documentElement?.removeAttribute("data-rask-prerendered");
    booting?.();
    booting = null;
    dropEarlyFolds();
}

// One in-app navigation, whoever asked: a click on a nav link, or front-end code through the bridge.
function navigate(url: URL, replace: boolean): void {
    if (isStill) {
        if (replace) location.replace(url.href); else location.assign(url.href);
        return;
    }
    // A form with unsaved edits (ConfirmLeave): the reader stays, or is being asked and this runs again.
    if (!mayLeave(() => navigate(url, replace))) return;
    // Stash the "#fragment" so applyNavScroll can scroll to the anchor once the new page commits
    // (the fragment is not sent to .NET).
    _pendingScrollHash = url.hash || "";
    send(replace
        ? {type: "navigate", path: stripBase(url.pathname), query: url.search, replace: true}
        : {type: "navigate", path: stripBase(url.pathname), query: url.search});
}

addressShown();
window.addEventListener("popstate", () => {
    // A move between #fragments of this page is the browser's alone (rask-fragment.ts).
    if (isStill || onlyFragmentMoved()) return;
    // Its page is announced when it arrives, though Back and Forward leave focus and scroll where they are.
    backOrForward();
    send({type: "navigate", path: stripBase(location.pathname), query: location.search, replace: true});
});

document.addEventListener("click", (e) => {
    const t = handlerClick(e);
    if (!t) return;
    // The dispatch promise resolves once the handler AND its render are done, and `settled` once the reads
    // that render went without are back: together, exactly how long the control has been waiting.
    const ticket = beginLoading(loadingTarget(t), t);
    // The click's PointerEvent, in MDN's fields (rask-dom-payload.ts).
    const sent = tell(t, "click", () => send(Object.assign(namesItsQuestion(raskDomPayload(e, "click")), { id: t.getAttribute("data-rask-on-click"), type: "click" })));
    if (ticket) sent.then(settled).finally(() => endLoading(ticket));
});

document.addEventListener("change", (e) => {
    const t = closestFrom(e.target, "[data-rask-on-change], [data-rask-on-files]");
    if (!t || !inRoot(t)) return;
    const asInput = t.tagName === "INPUT" ? t as HTMLInputElement : null;
    if (asInput && asInput.type === "file" && asInput.hasAttribute("data-rask-on-files")) {
        const files = asInput.files;
        if (!files || files.length === 0) return;
        const metas = registerFiles(asInput, files);
        // Marked until the handler and its render are done; what it has read of the files is its progress.
        const upload = beginUpload(asInput);
        send({id: t.getAttribute("data-rask-on-files"), type: "files", files: metas}).finally(upload.end);
        return;
    }
    // A control that waits for the next action is not sent by its own change (rask-input.ts). The
    // frame, and what a lagging render must not write back over it, come from there for both hosts.
    if (t.hasAttribute("data-rask-on-change") && !waitsForAction(t) && !changeSent(t)) {
        tell(t, "change", () => {
            send(changeFrame(t));
        });
    }
});

watchGestures(document);
watchPresses(document);
document.addEventListener("submit", (e) => {
    const t = closestFrom(e.target, "[data-rask-on-submit]");
    if (!t || !inRoot(t)) return;
    e.preventDefault();
    // A form or a button that asks first (`.Confirm`, rask-confirm.ts), before anything is held or sent; a
    // form already submitting drops the submit without asking.
    if (isSubmitting(t) || repeatsGesture() || !submitConfirmed(t, (e as SubmitEvent).submitter ?? null)) return;
    // A form already submitting takes no second submit, and this one is held until .NET is done with it
    // (rask-submitting.ts). The form's own button shows the wait. Mirrors rask.ts.
    const hold = holdForm(t);
    if (!hold) return;
    // A refusal takes the reader to the first invalid field once its render is on the page (rask-first-invalid.ts).
    const watch = watchSubmit(t);
    const submitter = loadingTarget((e as SubmitEvent).submitter ?? null);
    const fileInputs = t.querySelectorAll<HTMLInputElement>('input[type="file"][name]');
    const fileFields: Record<string, unknown> = {};
    for (const input of fileInputs) {
        if (!input.files || input.files.length === 0) continue;
        fileFields[input.name] = registerFiles(input, input.files);
    }

    // A submit handler is only ever bound to a <form>, which is what makes FormData legal here.
    const fd = new FormData(t as HTMLFormElement);
    const obj: Record<string, unknown> = Object.create(null); // a field may be called what every object has
    fd.forEach((v, k) => {
        // File parts are carried by fileFields above, under a ref rather than inline.
        if (typeof v !== "string") return;
        obj[k] = k in obj ? ([] as unknown[]).concat(obj[k], v) : v; // several boxes ticked under one name
    });
    if (Object.keys(fileFields).length > 0) obj.__files = fileFields;
    const ticket = beginLoading(submitter, (e as SubmitEvent).submitter ?? t, true, true);
    const sent = send({id: t.getAttribute("data-rask-on-submit"), type: "submit", form: obj});
    sent.then(settled).finally(() => {
        endLoading(ticket);
        releaseForm(hold);
        submitAnswered(watch);
    });
});

// ----- IJSRuntime bridge -----------------------------------------------------
// Called by Rask.Wasm.JSInterop.BeginInvokeJSImport (a [JSImport]). The dispatcher itself is shared
// with the Server host (rask-js-invoke.ts); this host parks an invoke behind the head-asset gate and
// ships its outcome back through the EndInvokeJSResult JSExport.

function endInvokeJSResult(taskId: string, success: boolean, result: unknown, error?: string): void {
    if (!dotnetExports || !dotnetExports.Rask || !dotnetExports.Rask.Wasm
        || !dotnetExports.Rask.Wasm.JSInterop) return;
    const payload = success
        ? [Number(taskId), true, (result === undefined ? null : result)]
        : [Number(taskId), false, error || "JS invocation failed"];
    try {
        dotnetExports!.Rask!.Wasm!.JSInterop!.EndInvokeJSResult!(JSON.stringify(payload));
    } catch (e) {
        console.error("[Rask] EndInvokeJSResult failed", e);
    }
}

export function beginInvokeJS(
    taskId: string,
    identifier: string,
    argsJson: string | null,
    resultType: number,
    targetInstanceId: string): void {
    // A Rask.* call waits while head assets are still loading or window.Rask.{TypeName} does not exist yet
    // (a first-render OnRenderedAsync racing its scoped script); the gate dispatches it when both clear.
    if (invokeGate.park({taskId, identifier, argsJson, resultType, targetInstanceId})) return;
    dispatchUnparked(taskId, identifier, argsJson, resultType, targetInstanceId);
}

function dispatchUnparked(
    taskId: string,
    identifier: string,
    argsJson: string | null,
    resultType: number,
    targetInstanceId: string): void {
    invokeJs(identifier, argsJson, resultType, Number(targetInstanceId),
        (success, result, error) => endInvokeJSResult(taskId, success, result, error));
}

// ----- DotNet shim (window.DotNet, for [JSInvokable]) -----
const dotNetPending = new Map<string, { resolve: (v: never) => void; reject: (e: Error) => void }>();
let nextDotNetCallId = 1;

window.DotNet = window.DotNet || {
    invokeMethodAsync<T = unknown>(assemblyName: string, methodIdentifier: string, ...args: unknown[]): Promise<T> {
        const callId = String(nextDotNetCallId++);
        return new Promise((resolve, reject) => {
            dotNetPending.set(callId, {resolve, reject});
            if (!dotnetExports || !dotnetExports.Rask || !dotnetExports.Rask.Wasm
                || !dotnetExports.Rask.Wasm.JSInterop) {
                dotNetPending.delete(callId);
                reject(new Error("Rask.Wasm.JSInterop not ready"));
                return;
            }
            dotnetExports.Rask.Wasm.JSInterop.BeginDotNetInvoke(
                callId, assemblyName, methodIdentifier, 0, JSON.stringify(args));
        });
    },
    disposeJSObjectReferenceById,
    // A live object handed to .NET as an IJSObjectReference (a Rask.Web event's device), held until disposed of.
    createJSObjectReference
};

export function endDotNetInvoke(resultJson: string): void {
    let msg;
    try {
        msg = JSON.parse(resultJson);
    } catch (e) {
        console.error("[Rask] endDotNetInvoke: malformed JSON", e);
        return;
    }
    const pending = dotNetPending.get(msg.callId);
    if (!pending) return;
    dotNetPending.delete(msg.callId);
    if (msg.success) pending.resolve(msg.result as never);
    else pending.reject(new Error(msg.error || "DotNet invocation failed"));
}
