
// What this host needs from the shared modules. Each of these used to arrive by being pasted into
// this IIFE at a `// @@RASK_*@@` marker, in an order the build had to get right and nothing checked;
// they are now an import list the compiler verifies.
//
// The framework's own browser shims (rask-api, browser/globals) and the delegated event router
// (rask-events) are imported for their side effects: each installs listeners or publishes a
// `window.__rask*` namespace that .NET reaches by dotted name, so there is nothing to bind.
import "../../Rask.Core/Resources/rask-page-proof.js";
import { applyDiff, applyFrameInvokes, type DiffOp } from "../../Rask.Core/Resources/rask-dom.js";
import {
    closestFrom,
    keepRuntimeScript,
    morph,
    raskDirtyFieldBase,
    raskFieldBase,
    raskIsDirtyField,
    raskNotePendingChecked,
    raskNotePendingValue,
    raskRadioGroup,
} from "../../Rask.Core/Resources/rask-morph.js";
import { changeFrame, changeSent, holdsUnsent, remember, sendTypedFirst, waitsForAction } from "../../Rask.Core/Resources/rask-input.js";
import {
    preloadNewHeadStylesheets,
    waitForUnappliedHeadCss,
} from "../../Rask.Core/Resources/rask-scoped.js";
import { hideProgress, PROGRESS_DELAY_MS, showProgress } from "../../Rask.Core/Resources/rask-progress.js";
import { backOrForward, installRouteAnnouncer, navigationShown } from "../../Rask.Core/Resources/rask-route-focus.js";
import { submitAnswered, watchSubmit, type SubmitWatch } from "../../Rask.Core/Resources/rask-first-invalid.js";
// A deleted row hands its focus to the one beside it (rask-row-focus.ts).
import "../../Rask.Core/Resources/rask-row-focus.js";
import { pollDevStatus, showDevError } from "../../Rask.Core/Resources/rask-deverror.js";
import { showHotReloadPill } from "../../Rask.Core/Resources/rask-hotreload.js";
import { createInvokeGate } from "../../Rask.Core/Resources/rask-head-assets.js";
import { setHost, standDown } from "../../Rask.Core/Resources/rask-host.js";
import { eventBatch, isHandlerEvent, pageApplied } from "../../Rask.Core/Resources/rask-batch.js";
import {
    beginLoading,
    endAllLoading,
    endLoading,
    fieldTarget,
    loadingTarget,
    type LoadingTicket,
} from "../../Rask.Core/Resources/rask-loading.js";
import { beginUpload, type Upload } from "../../Rask.Core/Resources/rask-upload.js";
import {
    holdForm,
    isSubmitting,
    releaseAllForms,
    releaseForm,
    repeatsGesture,
    watchGestures,
    type FormHold,
} from "../../Rask.Core/Resources/rask-submitting.js";
import {
    createTransportChooser,
    openHttpConnection,
    OPEN_TIMEOUT_MS,
    pageTimeout,
    type LiveConnection,
} from "./rask-http-transport.js";
import { ASK_TIMEOUT_MS, createAuthWatch, type WhoAnswer } from "../../Rask.Core/Resources/rask-auth-watch.js";
import { createUnacked, newestSeq } from "../../Rask.Core/Resources/rask-resend.js";
import { hibernationRefusal, holdsEdits, mediaPlaying } from "./rask-hibernate.js";
import { tellIfHidden } from "../../Rask.Core/Resources/rask-visibility.js";

import "../../Rask.Core/Resources/rask-api.js";
import { tellFailedImages } from "../../Rask.Core/Resources/rask-events.js";
// Before the connection opens, which is a request that carries it: the reader's time zone (Reader.TimeZone).
import "../../Rask.Core/Resources/rask-zone.js";
import { loadHooksOnDemand } from "../../Rask.Core/Resources/rask-hook-loader.js";
import { mayLeave } from "../../Rask.Core/Resources/rask-owned.js";
import { answered, awaiting, BUSY_MARK, holdsUnsaved, tell, unasked } from "../../Rask.Core/Resources/rask-owned.js";
import { raskDomPayload } from "../../Rask.Core/Resources/rask-dom-payload.js";
import { handlerClick, inAppUrl, navLinkClick } from "../../Rask.Core/Resources/rask-clicks.js";
import { addressShown, onlyFragmentMoved, writeEntry } from "../../Rask.Core/Resources/rask-fragment.js";
import { namesItsQuestion, pagesCaughtUpBy, submitConfirmed } from "../../Rask.Core/Resources/rask-confirm.js";
import { connectionIs } from "../../Rask.Core/Resources/rask-offline.js";
import { pressed, watchPresses } from "../../Rask.Core/Resources/rask-press.js";
import { busy, busyUntil, busyWhile } from "../../Rask.Core/Resources/rask-busy.js";
import {
    createJSObjectReference,
    disposeJSObjectReferenceById,
    invokeJs,
} from "../../Rask.Core/Resources/rask-js-invoke.js";

(function () {
    "use strict";

    // Singleton guard. The runtime is a per-document singleton that binds global document-level event
    // listeners (click/input/change/submit) and owns the WS. A client-side navigation that applies a
    // full-HTML reply can re-insert the runtime <script src> (morph re-adds it), re-executing this IIFE
    // in the SAME document — every extra instance binds another set of document listeners, so a single
    // click/input then dispatches to the server once per instance (handlers double-fire; e.g. a dropdown
    // toggle opens then immediately closes). Bail if we have already booted this document; a real full
    // page load resets window, so this only dedupes spurious in-document re-execution, never a
    // legitimately fresh page.
    //
    // The shared modules were read before this line and have bound their listeners already. standDown() is
    // what makes those answer nothing, where they used to throw "inRoot() was called before a host was
    // installed" at every keystroke for the rest of the document's life. The morph no longer runs this
    // script a second time (keepRuntimeScript, below), so this is for a copy that arrives some other way.
    if (window.__raskBooted) {
        standDown();
        return;
    }
    window.__raskBooted = true;

    let root = document.querySelector("[data-rask-root]");
    if (!root) {
        standDown();
        return;
    }

    // Development-only affordances gate on this. The server stamps data-rask-dev onto <body> only
    // when the app is in Development AND running under `dotnet watch`, so in production the flag is
    // absent and every branch below it is unreachable — even if a dev frame somehow arrived.
    const devMode = root.hasAttribute("data-rask-dev");

    // Serializes render application across messages. A navigation diff may defer its
    // body swap until the new page's scoped CSS applies (waitForUnappliedHeadCss), which
    // opens a microtask/timer gap during which the next WS message could arrive. Both
    // the diff and full-HTML paths chain through this tail promise so a deferred body
    // always commits before the following message's ops — paths in a later diff are
    // computed against the render this one produces, so they must not be applied first.
    let _renderQueue: Promise<unknown> = Promise.resolve();

    // Puts a frame's render in line. The page is busy from the moment the frame arrives until its render is on the
    // page, a body held for its stylesheet included (rask-busy.ts).
    // The render's own promise (a body held for its stylesheet) is handed back to the queue, which waits for it: a
    // frame that arrived while the one before still waited used to run at once, ahead of it (#1348).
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
        _renderQueue = _renderQueue.then(run, run);
    }
    // What waits until the page holds every page the server sent before it was asked: a `.Confirm` yes pressing
    // its button again (rask-confirm.ts). The server answers `caughtUp` behind them all, in order, and what waits
    // runs once they are on screen — however long a slow line or the browser's own dialog kept them on the way.
    // It runs on exactly that page, before any page sent after the answer: the server kept that page's handlers as
    // it answered, so a press read from it reaches the handler pressed however many pages the server has drawn
    // since — a board redrawn every few dozen ms is always further on than the press can catch up with.
    const caughtUpWaits = new Map<number, () => void>();
    let caughtUpAsked = 0;
    pagesCaughtUpBy(function (then: () => void): void {
        const n = ++caughtUpAsked;
        caughtUpWaits.set(n, then);
        send({type: "caughtUp", n});
    });
    // The "#fragment" of an intercepted nav-link click. The fragment never leaves the
    // browser (the navigate message carries only path+query, and the server's history
    // url has no hash), so we stash it here on click and consume it when the matching
    // push reply commits — scroll to that anchor, else to the top. Cleared on consume.
    let _pendingScrollHash = "";
    // CSS_FOUC_GUARD_MS + the scoped-CSS FOUC gating functions (waitForUnappliedHeadCss /
    // preloadNewHeadStylesheets) come from rask-scoped, imported at the top of this file.

    // Read once. A host mapped under a path base (MapRask(pathBase: "/appA")) says so on this
    // script's own tag, data-rask-base="/appA/", so the app never writes a <base> for the runtime
    // (#1235). Failing that, an explicit <base href> element, for a prefix only a reverse proxy
    // knows; it resolves to the directory portion of the base href.
    // When neither is present we default to "/" — server-rendered pages carry no <base>, and
    // document.baseURI would otherwise fall back to the current route URL (e.g. /realtime/BTC),
    // yielding a bogus "/realtime/" base that breaks the WS/asset URLs on every deep route.
    let basePath: string | null = null;

    function getBasePath() {
        if (basePath !== null) return basePath;
        const declared = document.querySelector("script[data-rask-base]")?.getAttribute("data-rask-base");
        if (declared && declared.charAt(0) === "/") {
            basePath = declared.charAt(declared.length - 1) === "/" ? declared : declared + "/";
            return basePath;
        }
        const baseEl = document.querySelector("base[href]");
        if (!baseEl) {
            basePath = "/";
            return basePath;
        }
        const p = new URL((baseEl as HTMLBaseElement).href, location.href).pathname;
        const last = p.lastIndexOf("/");
        basePath = last < 0 ? "/" : p.slice(0, last + 1);
        return basePath;
    }

    function stripBase(pathname: string): string {
        const b = getBasePath();
        if (b === "/" || !pathname) return pathname;
        if (pathname === b.slice(0, -1) || pathname === b) return "/";
        return pathname.indexOf(b) === 0 ? "/" + pathname.slice(b.length) : pathname;
    }

    function prependBase(url: string): string {
        const b = getBasePath();
        if (b === "/" || typeof url !== "string" || url.charAt(0) !== "/" || url.indexOf(b) === 0) return url;
        return b + url.slice(1);
    }

    // Not a constant: when the server rebuilds this page from a resume record it does so as a NEW
    // session, and tells us by re-stamping data-rask-root on the document it sends back. Treating the
    // id as derived from the document rather than as a value read once at startup means the next
    // reconnect claims the session we actually have.
    let sessionId = root.getAttribute("data-rask-root");

    // The sealed record that lets a server which has never heard of this session rebuild the page
    // anyway — after a restart, a redeploy, or (later) a reconnect routed to another node. Opaque
    // here: it is encrypted and signed by the server, and we only ever hand it back. Mirrored into
    // sessionStorage so a plain F5 resumes too, and keyed by the storage key alone because
    // sessionStorage is already scoped to this tab and origin. It dies with the tab, which is the
    // lifetime we want — a record is state, not a credential, and never outlives the browsing session.
    const RESUME_STORAGE_KEY = "rask.resume";
    let resumeToken: string | null = null;
    try {
        resumeToken = sessionStorage.getItem(RESUME_STORAGE_KEY);
    } catch (err) {
        // Storage can throw outright in a partitioned or cookie-blocked context. Resume then works
        // for a reconnect (the token still lives in memory) but not across an F5. Not worth failing over.
    }

    // The page's own record, bound to the session it was served with: if a starved tab reaches the server only after
    // that session was let go, the page is rebuilt where it stands rather than reloaded. It is newer than anything a
    // previous page of this tab left in storage, so it replaces that.
    const pageResume = root.getAttribute("data-rask-resume");
    if (pageResume) {
        root.removeAttribute("data-rask-resume");
        resumeToken = pageResume;
    }

    function rememberResumeToken(token: string | null): void {
        resumeToken = token;
        try {
            if (token === null) sessionStorage.removeItem(RESUME_STORAGE_KEY);
            else sessionStorage.setItem(RESUME_STORAGE_KEY, token);
        } catch (err) {
            // See above — memory-only is a working degradation.
        }
    }

    function forgetResumeToken() {
        resumeToken = null;
        try {
            sessionStorage.removeItem(RESUME_STORAGE_KEY);
        } catch (err) {
        }
    }

    function tabStorage(): Storage | null {
        try {
            return typeof sessionStorage === "undefined" ? null : sessionStorage;
        } catch (e) {
            return null;
        }
    }

    const proto = location.protocol === "https:" ? "wss:" : "ws:";
    const baseWsUrl = proto + "//" + location.host + prependBase("/rask/ws");

    // Which transport the next connection uses: a WebSocket, unless this tab has already proved it cannot have
    // one (see createTransportChooser). Remembered per tab, so a network that blocks sockets costs one failed
    // attempt per tab rather than one per reconnect.
    const chooser = createTransportChooser(tabStorage(), () => Date.now());
    let conn: LiveConnection | null = null;
    // The HTTP connection, when that is what is open — the only transport that needs telling a tab has gone.
    let httpConn: ReturnType<typeof openHttpConnection> | null = null;
    // Set for closes the runtime asks for itself (a sign-in, an expired session). Those are never evidence that
    // the network is dropping sockets.
    let deliberateClose = false;
    // What waits for a connection, with the newest event seq each carries (rask-resend.ts).
    const queue: { message: string; seq: number }[] = [];
    // What left on a connection and no ack has answered yet: the next connection sends it first.
    const unacked = createUnacked();
    let open = false;
    // Whether a connection has opened before, and so whether the whole page the server sends a new one is a
    // catch-up: what the browser has is no longer known, and the page repeats every field it did not change.
    let openedBefore = false;
    let catchUpOwed = false;
    let attempt = 0;
    let reconnectTimer: ReturnType<typeof setTimeout> | null = null;
    let suppressEvents = false;
    // Set while the connection is dropped on purpose because the browser's credential changed (rask-auth-watch.ts):
    // the next one opens at once, with no backoff and nothing on screen.
    let authReopen = false;
    // Other tabs of this browser, for the one thing they tell each other: the credential changed, ask again.
    const authChannel = typeof BroadcastChannel === "function" ? new BroadcastChannel("rask-auth") : null;
    // Bounded by the page's own time, as the stream's open is: a page starved of CPU is not given up on for being
    // slow to read the answer. A late, failed or refused question is no answer (rask-auth-watch.ts): not a change,
    // but what waited for it never leaves on this connection.
    function askWho(): Promise<WhoAnswer | null> {
        const asking = new AbortController();
        const stop = pageTimeout(() => asking.abort(), ASK_TIMEOUT_MS);
        return fetch(prependBase("/_rask/auth/who"), {
            credentials: "same-origin",
            cache: "no-store",
            headers: {"rask-session": sessionId ?? ""},
            signal: asking.signal,
        }).then((response) => response.ok ? response.json() as Promise<WhoAnswer> : null)
            .finally(stop);
    }
    const authWatch = createAuthWatch({
        ask: askWho,
        reopen: reopenForAuth,
        release: flushQueue,
        tellOthers: () => authChannel?.postMessage(1),
        wait: (again, ms) => { pageTimeout(again, ms); },
        now: () => Date.now(),
        focused: () => document.hasFocus(),
        visible: () => document.visibilityState === "visible",
        cookieOnEveryFrame: () => httpConn !== null,
        bootedWithUser: root.hasAttribute("data-rask-user"),
        socket: true,
    });
    if (authChannel) authChannel.onmessage = () => authWatch.noticed(true);
    // A tab waking from hibernation asks nobody who it is: the connection it opens carries the cookie as it is now,
    // and a question naming the session it let go would be answered as a change, and drop that connection.
    function noticed(): void {
        if (!hibernated && !waking) authWatch.noticed();
    }
    document.addEventListener("visibilitychange", () => {
        if (document.visibilityState === "visible") {
            noticed();
            wake();
        } else {
            authWatch.left();
        }
    });
    window.addEventListener("focus", () => noticed());
    window.addEventListener("blur", () => authWatch.left());
    // A page brought back from the back/forward cache was never told anything while it was there.
    window.addEventListener("pageshow", (e: PageTransitionEvent) => {
        if (e.persisted) {
            noticed();
            wake();
        }
    });
    // The overlay's words, in the page's language: the first response carries them in a
    // `<script type="application/json" id="rask-texts">` (a JSON array, in the order below) — RaskStrings.Get, so an
    // app's translation wins. The English is what a page without it says.
    const CONNECTION_TEXTS = ["Reconnecting…", "You're offline — waiting to reconnect…", "Still trying to reconnect…",
        "Retry now", "Reload", "Updating…", "Authenticating…", "Your session timed out. Reload to continue."];
    const [T_RECONNECTING, T_OFFLINE, T_STILL_TRYING, T_RETRY, T_RELOAD, T_UPDATING, T_AUTHENTICATING, T_TIMED_OUT] =
        [0, 1, 2, 3, 4, 5, 6, 7];
    function connectionText(index: number): string {
        try {
            const raw = document.getElementById("rask-texts")?.textContent;
            const said = raw ? JSON.parse(raw) as unknown : null;
            if (Array.isArray(said) && typeof said[index] === "string") return said[index] as string;
        } catch (e) {
            // A page that says nothing legible says it in English.
        }
        return CONNECTION_TEXTS[index];
    }
    const overlay = installOverlay();
    // The reconnect overlay doubles as the auth-handshake indicator. During a sign-in/out the
    // socket is deliberately closed and reconnected to pick up the new cookie; that reconnect is
    // an authentication step, not a dropped connection, so the overlay says "Authenticating…"
    // instead of "Reconnecting…" for its duration.
    const overlayMsg = overlay.querySelector(".rask-overlay__msg");
    let authInProgress = false;
    // Wait this long after a drop before showing the full-screen overlay, so a sub-second network blip
    // that reconnects fast never flashes the blur + inert freeze over the whole app.
    const OVERLAY_GRACE_MS = 700;
    // After this many failed reconnect attempts (~7.5s of backoff), escalate the overlay from the
    // neutral "Reconnecting…" to a "still trying / you're offline" state with a manual Retry button.
    const ESCALATE_AFTER_ATTEMPTS = 4;
    // Fallback auto-reload delay after the server reports the session is gone (see showSessionExpired).
    const SESSION_EXPIRED_RELOAD_MS = 4000;
    // Dev-only counterpart: under `dotnet watch` an unknown session means the app just restarted for
    // a rude edit, so there is nothing to wait for — get back on screen.
    const DEV_RESTART_RELOAD_MS = 250;
    // The server told us it is shutting down, so the reload is a deployment, not a timeout. Reload fast:
    // a blue-green swap moves the proxy to the replacement BEFORE stopping this one, so the replacement
    // is already serving by the time we get here.
    const SHUTDOWN_RELOAD_MS = 250;
    // Where the pre-reload scroll/focus snapshot lives. Keyed by path so a reload that lands somewhere
    // else (a redirect, a changed route) never restores a position from an unrelated page.
    const RESTORE_KEY = "rask:restore";
    // The user's in-progress edits, in their OWN key rather than widened into the one above. A page with
    // a large textarea can push a single setItem over quota, and losing the scroll position because the
    // field snapshot didn't fit would trade a working feature away for a new one.
    const RESTORE_FIELDS_KEY = "rask:restore:fields";
    // Converge messages the field restore produces at boot. They cannot be sent from there: send() runs
    // through stampSeq, which reads `seqCounter` — declared far below and therefore still in its temporal
    // dead zone at boot. The ReferenceError would be swallowed by the restore's own catch and take the
    // whole restore down silently. They go out from the socket's open handler instead.
    const pendingConverge: unknown[] = [];
    // Never carried across a reload, on either side: a secret, something the client cannot reproduce, or
    // a control whose "value" was never user input to begin with.
    const RESTORE_SKIP_TYPES = ["password", "file", "hidden", "image", "submit", "reset", "button"];
    const RESTORE_SKIP_AUTOCOMPLETE = ["cc-", "one-time-code", "current-password", "new-password"];
    // Caps, so one page with a big editor can't fill the origin's session storage. Overflow drops the
    // individual field rather than the snapshot — a partial restore beats none.
    const RESTORE_MAX_FIELDS = 100;
    const RESTORE_MAX_FIELD_CHARS = 8 * 1024;
    const RESTORE_MAX_TOTAL_CHARS = 64 * 1024;
    let overlayTimer: ReturnType<typeof setTimeout> | null = null;
    let sessionExpired = false;
    let serverShuttingDown = false;
    // The tab agreed to hibernate (rask-hibernate.ts): its session on the server is let go, and the page waits,
    // unconnected and unchanged, until the tab is looked at again. Then it connects, and the server rebuilds the page
    // from the record the offer carried.
    let hibernated = false;
    // Set from waking until the server answers: a record it refuses (expired, another user) reloads the page quietly.
    let waking = false;
    // Calls into the browser the server asked for, from the frame that carried them until they are answered.
    let jsCallsRunning = 0;
    // The one free retry a known redeploy gets before the ordinary backoff takes over. Without it a
    // replacement that isn't up yet would spin: every failed connect closes, and every close would take
    // the immediate-retry branch again.
    let shutdownRetryUsed = false;

    function setOverlayMessage(text: string): void {
        if (overlayMsg) overlayMsg.textContent = text;
    }

    function setInert(value: boolean): void {
        if ("inert" in document.body) document.body.inert = value;
    }

    // Before the socket: if the last page left a restore point (it was reloaded onto a replacement
    // server), put the user back where they were. The GET shell is fully server-rendered by now, so the
    // scroll target already exists.
    //
    // Fields first, then scroll and focus: the focused field is often one of the restored ones, and
    // writing its value after focusing it would drop the caret rather than leave it after the text.
    applyRestoreFields();
    applyRestorePoint();
    // Busy until the page has a connection, and again from a drop until it has one back (rask-busy.ts): what the
    // reader does meanwhile waits, unanswered. A session that has expired is not coming back, and lets go.
    const connecting = busyWhile();
    connect();

    function connect() {
        // Single-flight: never open a second connection while one is connecting or open. The online event and
        // the Retry button both funnel here, and while connecting `open` is still false, so without this guard
        // they would spawn a duplicate session that double-dispatches every frame.
        if (conn && (conn.isConnecting || conn.isOpen)) {
            return;
        }

        deliberateClose = false;
        connecting(true);
        if (chooser.next() === "http") {
            connectHttp();
        } else {
            connectWebSocket();
        }
    }

    // What waited — for a connection, or for an answer about who the browser is now — leaves in the order it came.
    function flushQueue(): void {
        if (!open || !conn || !conn.isOpen) return;
        for (const m of queue) put(m.message, m.seq);
        queue.length = 0;
    }

    function put(message: string, seq: number): void {
        conn!.send(message);
        unacked.sent(message, seq);
    }

    // The browser's credential is not the one this connection opened with. Open it again, so the upgrade carries
    // the new one: the server then adopts the principal, or refuses the tab, as it does for any connection. False when
    // nothing was dropped — no connection open (the next one's upgrade carries the new cookie anyway), or the close
    // failed — so the watch lets what it holds go instead of waiting for an open that is not coming.
    function reopenForAuth(): boolean {
        if (!conn || !conn.isOpen) return false;
        authReopen = true;
        try {
            deliberateClose = true;
            conn.close(1000, "auth-changed");
            return true;
        } catch (e) {
            authReopen = false;
            deliberateClose = false;
            return false;
        }
    }

    // Everything a connection does once it is open, whichever transport carries it. `sendHello` is the socket's:
    // an HTTP stream names its session in the request that opened it, so there is no hello to send.
    function onConnectionOpen(sendHello: ((hello: string) => void) | null): void {
        open = true;
        connecting(false);
        catchUpOwed = openedBefore;
        openedBefore = true;
        connectionIs(false);
        attempt = 0;
        suppressEvents = false;
        if (sendHello) {
            // The resume record rides along so a server that doesn't know this session can rebuild the page
            // instead of telling us to reload. A server that DOES know it ignores the field entirely — the intact
            // session is always the better outcome, and is what a normal reconnect within the grace period gets.
            const hello: { type: string; session: string | null; resume?: string; sent?: number } =
                {type: "hello", session: sessionId};
            if (resumeToken) hello.resume = resumeToken;
            if (unacked.newest > 0) hello.sent = unacked.newest;
            sendHello(JSON.stringify(hello));
        }
        // The upgrade has just carried the browser's cookie as it is now, so nothing is owed an answer.
        authWatch.opened();
        // What the last connection carried and nobody answered goes first: it happened before anything waiting.
        for (const message of unacked.again()) conn!.send(message);
        flushQueue();
        // A question the last connection may have dropped is asked again: an answer that finds nothing waiting
        // is ignored.
        for (const n of caughtUpWaits.keys()) send({type: "caughtUp", n});
        // Values the field restore put back into the DOM at boot, pushed to the server now that there is a
        // connection to push them over — so the model ends up holding what the page shows rather than the
        // pristine values it rendered. Sent after the hello, so the session exists. The runtime's doing, not an
        // action: a restored field that waits goes on waiting (rask-owned.ts).
        unasked(() => {
            for (const payload of pendingConverge) send(payload);
        });
        pendingConverge.length = 0;
        tellFailedImages(false);
        // A page opened, or reconnected, in a background tab: what it polls waits until the reader looks.
        tellIfHidden();
        // Auth reconnect completed — restore the default message for any future drop.
        if (authInProgress) {
            authInProgress = false;
            setOverlayMessage(connectionText(T_RECONNECTING));
        }
        hideOverlay();
    }

    function connectWebSocket(): void {
        const socket = new WebSocket(baseWsUrl);
        let opened = false;

        // A socket that neither opens nor fails — a proxy that swallows the upgrade — would otherwise leave the
        // page waiting for ever. Give up on it, and let the next attempt try HTTP.
        const stopOpenTimeout = pageTimeout(() => {
            if (opened) return;
            chooser.wsFailedBeforeOpen();
            try {
                socket.close();
            } catch (e) {
                // Already closing.
            }
        }, OPEN_TIMEOUT_MS);

        conn = {
            get isOpen() {
                return socket.readyState === WebSocket.OPEN;
            },
            get isConnecting() {
                return socket.readyState === WebSocket.CONNECTING;
            },
            send(message: string) {
                socket.send(message);
            },
            close(code: number, reason: string) {
                socket.close(code, reason);
            },
        };
        httpConn = null;

        socket.addEventListener("open", () => {
            opened = true;
            stopOpenTimeout();
            chooser.wsOpened();
            onConnectionOpen((hello) => socket.send(hello));
        });

        socket.addEventListener("message", (e: MessageEvent) => onFrame(e.data));

        // A socket that never opened, where HTTP is now the candidate, hands straight over. The network refused
        // the upgrade: that is not a dropped connection, and waiting out the reconnect backoff first would only
        // leave the page inert for nothing. Once per socket — one failure fires both `error` and `close`. If HTTP
        // fails as well, its close goes through the ordinary backoff, so an outage still backs off.
        let handedOver = false;
        function failedBeforeOpen(): boolean {
            chooser.wsFailedBeforeOpen();
            if (handedOver || sessionExpired) return true;
            if (reconnectTimer !== null || chooser.next() !== "http") return false;
            handedOver = true;
            connect();
            return true;
        }

        socket.addEventListener("close", (e: CloseEvent) => {
            stopOpenTimeout();
            if (opened) {
                chooser.wsClosed(deliberateClose);
            } else if (failedBeforeOpen()) {
                return;
            }
            scheduleReconnect(e.code);
        });
        socket.addEventListener("error", () => {
            if (!opened && failedBeforeOpen()) return;
            scheduleReconnect();
        });
    }

    function connectHttp(): void {
        const connection = openHttpConnection({
            sessionId: sessionId ?? "",
            url: (kind) => prependBase("/_rask/" + kind),
            resumeToken,
            sent: unacked.newest,
            onOpen: (session) => {
                // The session the server attached: a rebuilt one has a new id, and the next reconnect must ask for
                // the session the tab now has. The full frame that follows re-stamps the document with it too.
                sessionId = session;
                // The stream opened where a socket could not: this network blocks WebSockets. Remember it.
                chooser.httpOpened();
                onConnectionOpen(null);
            },
            onFrame: (text) => onFrame(text),
            onClose: (code, _reason, opened) => {
                // HTTP failing as well means the server was down, not that sockets are blocked.
                if (!opened) chooser.httpFailedBeforeOpen();
                scheduleReconnect(code);
            },
        });
        conn = connection;
        httpConn = connection;
    }

    // One frame from the server, whichever transport carried it.
    function onFrame(raw: string): void {
        let data;
        try {
            data = JSON.parse(raw);
        } catch (err) {
            return;
        }
        const devtools = window.__raskDevtoolsHook;
        if (devtools) devtools.recv(data, new TextEncoder().encode(raw).length);
        // Once the session is known-gone, ignore any late frames still in flight — they would apply
        // against a session the server has already discarded, flashing inconsistent UI before reload.
        if (sessionExpired) {
            return;
        }
        if (data.type === "session" && data.status === "unknown") {
            // The server could not rebuild us — either we carried no record, or it refused the one
            // we had (expired, issued to another user, or sealed under a key ring this host does not
            // have). Drop it: replaying a record the server has already refused just fails again on
            // every future reconnect, and keeps a stale page's state alive across the reload.
            forgetResumeToken();
            // A tab that slept past its record's lifetime held nothing unsaved when it agreed to sleep: it loads the
            // page again, where the reader left it, with nothing to say about it.
            if (waking) {
                waking = false;
                sessionExpired = true;
                saveRestorePoint();
                location.reload();
                return;
            }
            showSessionExpired();
            return;
        }
        waking = false;
        // The server asks a tab out of sight to hibernate. Carries no html.
        if (data.type === "hibernate") {
            answerHibernation(data);
            return;
        }
        // The path we navigated to belongs to another application on this host (a mounted one, or the
        // host when this is a mounted one), which this session cannot render. Load it as a page, so its
        // request builds that application's root. `replace` mirrors the navigation it answers: a popstate
        // is already at that entry, a link click is not.
        if (data.type === "location" && typeof data.url === "string") {
            // Only ever a page on this host: the frame names a path here, and nothing it carries may take the
            // visitor to another site or run as script (a javascript: URL has an opaque origin, so it fails too).
            // `outside` is a page of this site the app does not render (Go.Out): its address is used as written.
            const target = new URL(data.outside ? data.url : prependBase(data.url), location.href);
            if (target.origin !== location.origin) return;
            // The server sent the reader there, as a handler's Go.To does, so the unsaved-changes guard is not
            // asked: a form that no longer says it is guarded guards nothing (rask-hooks/leave.ts).
            if (data.outside) {
                document.querySelectorAll("form[data-rask-confirm-leave]").forEach(function (form) {
                    form.removeAttribute("data-rask-confirm-leave");
                });
            }
            if (data.replace) location.replace(target.href); else location.assign(target.href);
            return;
        }
        // Dev-only: the coordinator finished applying an edit and every session has repainted.
        // Purely an indicator — the DOM was already updated by the render that preceded this
        // frame, so it must NOT fall through to applyFullReply (which would morph the document
        // against a payload that carries no html).
        if (data.type === "hotReload") {
            if (devMode && data.status === "applied") showHotReloadPill();
            return;
        }
        // The server is shutting down (a redeploy, a restart). This frame only *announces* it — the
        // close that follows drives what happens next, and deliberately so: the announcement's job is
        // to make the drop expected, so the client can reconnect at once instead of walking the
        // backoff ladder guessing whether the server is coming back. Whether the reconnect lands on a
        // host that can rebuild this page, or on one that has never heard of it, is the server's
        // answer to give — not something to pre-empt here with a reload.
        //
        // Carries no html, so like the hotReload frame it must NOT fall through to applyFullReply.
        // Deliberately not dev-gated: production is exactly where this matters.
        if (data.type === "shutdown") {
            serverShuttingDown = true;
            setInert(true);
            if (overlayTimer !== null) {
                clearTimeout(overlayTimer);
                overlayTimer = null;
            }
            showOverlay();
            setOverlayMessage(connectionText(T_UPDATING));
            setRetryButton(null);
            return;
        }
        // Handler ack: resolve the slow-link pending bar. Handled synchronously here
        // (not inside _renderQueue) so a CSS-gated deferred body swap can't keep the
        // bar up after the round-trip has actually completed.
        if (data.type === "ack") {
            satisfySeq(data.seq);
            if (typeof data.seq === "number") unacked.acked(data.seq);
            // What the reader opened or shut is the render's again once the answer to it is on the page — and
            // that render is in the queue ahead of this, not necessarily applied (rask-owned.ts).
            const seq = data.seq;
            if (typeof seq === "number") {
                // A form takes the next submit once what answers this one is drawn: let go while that render still waits for
                // its stylesheet, the page the reader has left took another.
                const answer = () => { settleForms(seq); answerUpTo(seq); };
                _renderQueue = _renderQueue.then(answer, answer);
            }
            return;
        }
        if (data.type === "caughtUp") {
            const then = caughtUpWaits.get(data.n);
            if (then) {
                caughtUpWaits.delete(data.n);
                _renderQueue = _renderQueue.then(then, then);
            }
            return;
        }
        // A refreshed resume record rides the render payload rather than arriving as its own
        // frame, so it appears on both shapes below. Taken here, before either is applied: it is
        // pure bookkeeping, changes nothing on screen, and must not wait on the render queue —
        // a drop between now and the paint should still leave us holding the newer record.
        if (typeof data.resume === "string") rememberResumeToken(data.resume);
        // A development fault the app survived. Like `resume` it rides the render payload rather
        // than arriving as its own frame, and like it, it is applied here rather than inside either
        // render path: the panel is a sibling of the app, so it must not wait on the render queue —
        // and showing it before the repaint is right, since the repaint is what puts the app back on
        // screen underneath it. Dev-gated twice: the server only sends it in development, and
        // devMode is read off the document (#607).
        if (data.devError) showDevError(data.devError);
        // Diff-mode payload (kind:"diff"): apply ops directly against the live DOM.
        // Both render paths chain through _renderQueue so a diff that defers its body
        // for a scoped-CSS load (see applyDiffReply) can't be overtaken by the next
        // message — paths in a later diff are computed against this render's output.
        if (data.kind === "diff" && Array.isArray(data.ops)) {
            enqueueRender(() => applyDiffReply(data));
            return;
        }
        enqueueRender(() => applyFullReply(data));
    }

    // The server offers to let this tab's session go while it is out of sight. The offer carries a record sealed now,
    // which the tab keeps whatever it answers. Yes only when the record carries everything that matters
    // (rask-hibernate.ts); the server asks again later otherwise.
    function answerHibernation(data: { resume?: unknown }): void {
        if (typeof data.resume === "string") rememberResumeToken(data.resume);
        const why = hibernationRefusal({
            hidden: document.visibilityState === "hidden",
            unsaved: holdsUnsaved() || holdsUnsent() || holdsEdits(root!),
            media: mediaPlaying(document),
            calls: jsCallsRunning + dotNetPending.size,
            busy: document.documentElement.hasAttribute(BUSY_MARK),
            waiting: queue.length + unacked.again().length,
        });
        hibernated = why === null;
        // The close that follows is the runtime's own doing, never evidence that the network drops sockets.
        if (hibernated) deliberateClose = true;
        unasked(() => send(why === null ? {type: "hibernate", ok: true} : {type: "hibernate", ok: false, why}));
    }

    // The tab is looked at again. A hibernated tab connects, and the server rebuilds its page from the record; one
    // whose session the server kept after all goes on with it.
    function wake(): void {
        if (!hibernated) return;
        hibernated = false;
        if (open || (conn && (conn.isOpen || conn.isConnecting))) return;
        waking = true;
        // What the reader does before the page is back waits; it would reach a page about to be redrawn.
        setInert(true);
        connect();
    }

    function scheduleReconnect(code?: number): void {
        if (reconnectTimer !== null || sessionExpired) return;
        // The server closed the connection the tab agreed to let go: nothing is wrong, and nothing is shown.
        if (hibernated) {
            open = false;
            resetPending();
            connecting(false);
            if (document.visibilityState === "visible") wake();
            return;
        }
        connecting(true);
        // Dropped on purpose, to be opened again with the cookie as it is now: no backoff, and nothing on screen.
        // What the reader does meanwhile waits in the queue and leaves on the new connection.
        if (authReopen) {
            authReopen = false;
            open = false;
            resetPending();
            attempt = 0;
            connect();
            return;
        }
        // Close code 1001 is "going away" — the drain's own close handshake. It is the belt to the
        // shutdown frame's braces: if the frame was missed (sent while this socket was mid-render, say),
        // the close status still identifies a deployment. An aborted socket is 1006, which is not this.
        // `error` carries no code, and neither does an HTTP stream that simply dropped.
        //
        // A known redeploy earns exactly ONE immediate retry, not a reload. Under a blue-green swap the
        // replacement is already serving before the old container is stopped, so the backoff's first
        // 500 ms is pure latency — and reloading here would throw away everything the reconnect could
        // still recover, since it is the reconnect (not this handler) that carries whatever the client
        // holds to a host that never knew this session. If that attempt also drops we fall through to the
        // ordinary ladder below, which is the right shape when the replacement genuinely is not up yet.
        if ((serverShuttingDown || code === 1001) && !shutdownRetryUsed) {
            shutdownRetryUsed = true;
            serverShuttingDown = true;
            open = false;
            resetPending();
            setInert(true);
            if (overlayTimer !== null) {
                clearTimeout(overlayTimer);
                overlayTimer = null;
            }
            showOverlay();
            setOverlayMessage(connectionText(T_UPDATING));
            setRetryButton(null);
            attempt = 0;
            connect();
            return;
        }
        open = false;
        resetPending();
        // The page cannot reach its app: `data-rask-offline` on <html> (rask-offline.ts) until the socket is back.
        connectionIs(true);
        // Freeze interaction immediately (inert) so events during the outage can't queue up and replay
        // as duplicate submits on reconnect. The *visible* blur overlay, by contrast, is debounced: an
        // auth handshake is deliberate (show at once), but an unexpected drop waits OVERLAY_GRACE_MS so a
        // fast reconnect never flashes the modal. connect()'s open handler cancels the pending show.
        setInert(true);
        if (authInProgress) {
            showOverlay();
        } else if (overlayTimer === null && !overlay.hasAttribute("data-show")) {
            overlayTimer = setTimeout(showOverlay, OVERLAY_GRACE_MS);
        }

        // Before claiming this is a network problem, ask whether it is a COMPILE problem (#603). Under
        // `rask dev` a failed rebuild leaves no server to tell us, which is exactly why this looked like a
        // dropped connection — and why the answer has to come from `rask dev` itself, over an endpoint
        // that outlives the app. A no-op in production, where the page carries no status URL.
        //
        // While the build is broken the reconnect overlay is taken down: "Reconnecting…" over a "Retry
        // now" that cannot work is the misleading half of this issue. The backoff below keeps running
        // underneath, so the moment the code compiles the app comes back on its own.
        pollDevStatus(
            function () {
                hideOverlay();
                setInert(false);
            },
            function () {
                // Compiles again. Put the overlay back if we are still not connected, so the last few
                // hundred milliseconds of reconnecting look the way they always did.
                if (!open && !sessionExpired) {
                    showOverlay();
                }
            });
        const delays = [500, 1000, 2000, 4000, 5000];
        const delay = delays[Math.min(attempt, delays.length - 1)];
        attempt++;
        reconnectTimer = setTimeout(() => {
            reconnectTimer = null;
            connect();
        }, delay);
        updateOverlayState();
    }

    // Reflect the current reconnect state in the (already-visible) overlay: after a few failed attempts,
    // or while the browser reports itself offline, escalate from the neutral spinner message to an
    // explanatory one and reveal a manual "Retry now" button. Left alone during an auth handshake and
    // once the session has expired (both own the overlay message).
    function updateOverlayState() {
        if (authInProgress || sessionExpired) return;
        const offline = ("onLine" in navigator) && !navigator.onLine;
        const escalated = offline || attempt > ESCALATE_AFTER_ATTEMPTS;
        // A redeploy keeps its own wording: the drop is explained, so "Still trying to reconnect…" would
        // report something wrong when we know exactly what is happening. But the escape hatch still
        // appears once the replacement is clearly not coming — a deploy CAN fail, and leaving the user on
        // a frozen "Updating…" with nothing to click would be worse than the reconnect state it replaced.
        if (serverShuttingDown) {
            setOverlayMessage(connectionText(T_UPDATING));
            setRetryButton(escalated ? connectionText(T_RETRY) : null);
            return;
        }
        setOverlayMessage(escalated
            ? connectionText(offline ? T_OFFLINE : T_STILL_TRYING)
            : connectionText(T_RECONNECTING));
        setRetryButton(escalated ? connectionText(T_RETRY) : null);
    }

    // Retry immediately: cancel the backoff wait, reset the attempt counter, and reconnect now.
    function retryNow() {
        if (sessionExpired) {
            location.reload();
            return;
        }
        if (reconnectTimer !== null) {
            clearTimeout(reconnectTimer);
            reconnectTimer = null;
        }
        attempt = 0;
        updateOverlayState();
        connect();
    }

    // The FALLBACK for a redeploy: we reconnected, and the host that answered could not carry this page
    // over — so a reload is the only way back. Quiet and quick, because this is still a deployment rather
    // than a failure, and the user should land where they were.
    //
    // Reached only from showSessionExpired, never from the close handler: a redeploy reconnects first (see
    // scheduleReconnect), and only the server's answer decides whether the page survives.
    function reloadForUpdate() {
        serverShuttingDown = true;
        // Reuse the expiry latch rather than running a parallel state machine: it drops late frames,
        // short-circuits scheduleReconnect, freezes updateOverlayState, and makes the overlay button
        // reload — all four of which are exactly what's wanted here too.
        sessionExpired = true;
        if (reconnectTimer !== null) {
            clearTimeout(reconnectTimer);
            reconnectTimer = null;
        }
        if (overlayTimer !== null) {
            clearTimeout(overlayTimer);
            overlayTimer = null;
        }
        saveRestorePoint();
        saveRestoreFields();
        setInert(true);
        showOverlay();
        setOverlayMessage(connectionText(T_UPDATING));
        setRetryButton(connectionText(T_RELOAD));
        setTimeout(function () { location.reload(); },
            devMode ? DEV_RESTART_RELOAD_MS : SHUTDOWN_RELOAD_MS);
    }

    // Stash where the user was, so the unavoidable reload doesn't also lose their place. Scroll and
    // focus only; the fields the user was editing are a separate snapshot under its own key, written
    // by saveRestoreFields below, because they can be large enough to fail a quota that this must not.
    function saveRestorePoint() {
        try {
            sessionStorage.setItem(RESTORE_KEY, JSON.stringify({
                path: location.pathname + location.search,
                y: window.scrollY || 0,
                id: (document.activeElement && document.activeElement.id) || ""
            }));
        } catch (e) {
            // Private mode, quota, disabled storage — losing the scroll position is not worth throwing.
        }
    }

    // Apply a restore point left by the reload above, once. Runs at boot: the GET shell is fully
    // server-rendered by the time this script executes, so the page is already tall enough to scroll.
    function applyRestorePoint() {
        let saved;
        try {
            saved = sessionStorage.getItem(RESTORE_KEY);
            // Consume unconditionally — a restore point must never apply to a second navigation.
            sessionStorage.removeItem(RESTORE_KEY);
        } catch (e) {
            return;
        }
        if (!saved) return;
        try {
            const point = JSON.parse(saved);
            if (!point || point.path !== location.pathname + location.search) return;
            if (point.y) window.scrollTo(0, point.y);
            if (point.id) {
                const el = document.getElementById(point.id);
                if (el && typeof el.focus === "function") el.focus({preventScroll: true});
            }
        } catch (e) {
            // A malformed entry is not worth breaking boot over.
        }
    }

    // ---- the field half of the restore point ----
    //
    // A reload after a redeploy used to throw away whatever the user had typed. It no longer does, and
    // the reason it is safe to re-apply an edit is that this is a THREE-WAY MERGE, not a guess:
    //
    //   base   what the server had rendered when the user first touched the field (captured then, by
    //          raskNoteDirtyField — see rask-morph.js for why it cannot be read off the DOM later)
    //   ours   what the user typed
    //   theirs what the REPLACEMENT server just rendered for the same field
    //
    // If theirs === base the replacement's state is unchanged, so the user's edit is still the newest
    // thing anyone knows and it goes back in. If they differ the replacement knows something this stale
    // copy doesn't, so it wins and the edit is dropped silently — which is what a reload did before any
    // of this existed, so nothing regresses. Restoring is then pushed BACK to the server (queueConverge)
    // so the model holds what the page shows; a form displaying values the server doesn't have is the
    // data loss this feature would otherwise create.

    // Never carried across the reload. Checked on both sides, so a field that becomes a secret (or is
    // disabled) in the replacement's render is not written to even if the old page snapshotted it.
    /** The two control families the restore snapshot covers. */
    type RestoreField = HTMLInputElement | HTMLTextAreaElement;

    function restoreExcluded(el: RestoreField): boolean {
        if (el.disabled || el.readOnly) return true;
        if (el.closest("[data-rask-no-restore]")) return true;
        if (RESTORE_SKIP_TYPES.indexOf(restoreTypeOf(el)) >= 0) return true;
        const auto = (el.getAttribute("autocomplete") || "").toLowerCase();
        for (const token of RESTORE_SKIP_AUTOCOMPLETE) {
            if (auto.indexOf(token) >= 0) return true;
        }

        return false;
    }

    // The control's kind, as the snapshot records it — persisted and re-checked on the far side, so a
    // deploy that turns a text field into a date one cannot have "42" written into it (which the
    // browser would sanitize to "", and we would then converge that empty string over the server's value).
    function restoreTypeOf(el: RestoreField): string {
        if (el.tagName === "TEXTAREA") return "textarea";
        return (el.getAttribute("type") || "text").toLowerCase();
    }

    // id, else name. Never the handler id: those are positional per render, so one from the old page
    // names a DIFFERENT handler on the new one — and the server dispatches on the id alone.
    //
    // A radio is keyed by its GROUP's name even when it carries an id, because its base and its value
    // are the group's ("which option is selected"), not the element's. Keyed by id, the far side would
    // resolve to that one member and leave its SIBLINGS unguarded — and checking a radio natively
    // un-checks the one the server had chosen, so the first pristine frame re-checks the server's
    // option, un-checks the restored one, and silently undoes the restore.
    function restoreKeyOf(el: RestoreField): string | null {
        if (restoreTypeOf(el) === "radio") return el.getAttribute("name") || "";
        return el.getAttribute("id") || el.getAttribute("name") || "";
    }

    // Resolve a key back to exactly one control — or, for radios, exactly one group — and otherwise to
    // nothing. `name` defaults to the bound property's name, so two forms binding the same property
    // render the same name; writing a restored value into the wrong one of them would be precisely the
    // data loss being avoided here. Ambiguity is refused rather than guessed at, on both sides, so it
    // degrades to doing nothing.
    /**
     * The field or radio group a restore key names, or <c>null</c> when it names nothing usable.
     *
     * Null and not an empty array, deliberately. Both call sites test `if (!group)`, so an empty
     * array reads as "found" and they walk on to `group[0]` — which is undefined, and the next line
     * asks it for its type. Collapsing the two cases while converting turned "nothing to restore"
     * into a TypeError on every reconnect that had one.
     */
    function restoreResolve(key: string): RestoreField[] | null {
        const matches: RestoreField[] = [];
        for (const el of root!.querySelectorAll<RestoreField>("input, textarea")) {
            if (restoreKeyOf(el) === key) matches.push(el);
        }

        if (matches.length === 0) return null;
        if (matches.length === 1) return matches;
        // Several: the only legitimate shape is one radio group (same name, same form owner).
        const form = matches[0].form;
        for (const el of matches) {
            if (restoreTypeOf(el) !== "radio" || el.form !== form) return null;
        }

        return matches;
    }

    // What the user has now, in the same shape as the base it will be compared against.
    function restoreCurrent(el: RestoreField, type: string): unknown {
        if (type === "checkbox") return !!(el as HTMLInputElement).checked;
        if (type === "radio") {
            for (const r of raskRadioGroup(el as HTMLInputElement)) {
                if (r.checked) return r.getAttribute("value") || "";
            }

            return "";
        }

        return el.value;
    }

    // Snapshot the fields the user actually edited. Only edited ones are candidates — raskNoteDirtyField
    // marks them on the first input/change — because a field the user never touched must keep whatever
    // the replacement renders for it, which may well be newer than what this page is holding.
    function saveRestoreFields() {
        try {
            const fields = [];
            const seen = Object.create(null);
            let budget = RESTORE_MAX_TOTAL_CHARS;
            for (const el of root!.querySelectorAll<RestoreField>("input, textarea")) {
                if (fields.length >= RESTORE_MAX_FIELDS) break;
                if (!raskIsDirtyField(el) || restoreExcluded(el)) continue;
                const key = restoreKeyOf(el);
                if (!key || seen[key]) continue;
                const group = restoreResolve(key);
                if (!group || group.indexOf(el) < 0) continue;   // ambiguous key
                const type = restoreTypeOf(el);
                const base = raskDirtyFieldBase(el);
                const ours = restoreCurrent(el, type);
                // Edited and edited back. Skipping is not just an optimisation: converging a `change`
                // marks the field touched, which would surface validation errors the user never caused.
                if (base === ours) continue;
                const chars = typeof ours === "string" ? ours.length : 0;
                if (chars > RESTORE_MAX_FIELD_CHARS || chars > budget) continue;
                budget -= chars;
                seen[key] = true;
                fields.push({k: key, t: type, b: base, v: ours});
            }

            if (fields.length === 0) return;
            sessionStorage.setItem(RESTORE_FIELDS_KEY, JSON.stringify({
                p: location.pathname + location.search,
                f: fields
            }));
        } catch (e) {
            // Private mode, quota, disabled storage. Its own try: the scroll point is already written
            // and must not be lost because the fields didn't fit.
        }
    }

    // Re-apply the snapshot, once. Runs at boot, BEFORE the socket and before the first server frame:
    // the GET shell is already rendered so every field exists, and applying now means the user never
    // watches their text vanish and come back.
    function applyRestoreFields() {
        let saved;
        try {
            saved = sessionStorage.getItem(RESTORE_FIELDS_KEY);
            // Consume unconditionally, like the scroll point: a snapshot that survived its own reload
            // would later write stale text onto an unrelated navigation.
            sessionStorage.removeItem(RESTORE_FIELDS_KEY);
        } catch (e) {
            return;
        }
        if (!saved) return;
        try {
            const snap = JSON.parse(saved);
            if (!snap || !snap.f || snap.p !== location.pathname + location.search) return;
            for (const entry of snap.f) restoreOneField(entry);
        } catch (e) {
            // A malformed entry is not worth breaking boot over.
        }
    }

    function restoreOneField(entry: RaskRestoreField): void {
        const group = restoreResolve(entry.k);
        if (!group) return;
        const el = group[0];
        if (restoreTypeOf(el) !== entry.t || restoreExcluded(el)) return;
        // The merge rule itself. Bases are compared to bases — never to a property: a number/date input
        // sanitizes an unparseable attribute away on `.value`, and null (the server rendered no `value`
        // at all, i.e. an uncontrolled input) is a different state from "".
        if (raskFieldBase(el) !== entry.b) return;

        if (entry.t === "radio") {
            let target = null;
            for (const r of group) {
                if ((r.getAttribute("value") || "") === entry.v) target = r;
            }
            if (!target) return;
            // Arm the whole group before flipping it. Checking one radio natively un-checks the one the
            // server had chosen, so a pristine catch-up frame would re-check that sibling and silently
            // undo the restore — the same reasoning as the change dispatch's group-wide guard.
            for (const r of group) raskNotePendingChecked(r, r.hasAttribute("checked"));
            (target as HTMLInputElement).checked = true;
            queueConverge(target, entry.t, entry.v);
            return;
        }

        if (entry.t === "checkbox") {
            raskNotePendingChecked(el, el.hasAttribute("checked"));
            (el as HTMLInputElement).checked = !!entry.v;
            queueConverge(el, entry.t, entry.v);
            return;
        }

        // Arm the value guard with what the REPLACEMENT rendered. The server computes its first
        // catch-up frame from its own pristine model — before our converge message can reach it — so
        // without this the restored text would be wiped and only flicker back afterwards. Anything
        // other than that pristine value, including the echo of our own converge, releases the guard.
        raskNotePendingValue(el, entry.b === null ? "" : String(entry.b));
        el.value = String(entry.v);
        queueConverge(el, entry.t, entry.v);
    }

    // Push a restored value back to the server so the model matches what the page now shows. The
    // handler id is read HERE, off the element the replacement just rendered, and never taken from the
    // snapshot — ids are positional per render, and dispatch keys on the id alone, so a persisted one
    // would not be rejected on the new page but would invoke whatever handler now occupies that slot.
    function queueConverge(el: RestoreField, type: string, value: unknown): void {
        // A control that waits for the next action had not been sent before the reload either: it waits again.
        if (waitsForAction(el)) {
            remember(el);
            return;
        }

        const inputId = el.getAttribute("data-rask-on-input");
        if (inputId) {
            pendingConverge.push({id: inputId, type: "input", value: String(value)});
            return;
        }

        const changeId = el.getAttribute("data-rask-on-change");
        // Nothing bound: the value lives only in the DOM anyway, and submitForm's FormData reads it
        // straight off the element — so the restore is already complete.
        if (!changeId) return;
        // A checkbox reports its state rather than its static "on" value, mirroring the change dispatch.
        pendingConverge.push({
            id: changeId,
            type: "change",
            value: type === "checkbox" ? (value ? "true" : "false") : String(value)
        });
    }

    // The server evicted this session (idle past RaskServerOptions.SessionGracePeriod), so the in-memory
    // UI state is gone and a reload is unavoidable. Warn the user and give them the click instead of
    // yanking the page out from under them mid-action; auto-reload as a fallback after a few seconds.
    function showSessionExpired() {
        // Same reply, two very different causes. During a redeploy this means the host we reconnected to
        // could not carry the page over, which is an update finishing — not a session that sat idle too
        // long. Say the true thing and get back on screen fast.
        if (serverShuttingDown) {
            reloadForUpdate();
            return;
        }

        // The tab had a user and its connection was refused: load the page again, and say so, so that a browser
        // that carries nobody any more lands on the sign-in page with the way back — and one that carries the
        // same user, or another, simply gets the page (RaskEndpointExtensions.SentToSignIn). No message: the
        // reader did nothing wrong, and the next page says what is needed.
        if (authWatch.hadUser) {
            sessionExpired = true;
            // Named for this app, so another one on the host ignores it. Over https under the __Host- prefix,
            // which the browser takes from this host alone: a neighbouring subdomain cannot plant it.
            const base = getBasePath();
            const app = encodeURIComponent(base === "/" ? "/" : base.slice(0, -1));
            document.cookie = location.protocol === "https:"
                ? "__Host-rask-ended=" + app + "; Max-Age=30; Path=/; SameSite=Lax; Secure"
                : "rask-ended=" + app + "; Max-Age=30; Path=/; SameSite=Lax";
            location.reload();
            return;
        }

        sessionExpired = true;
        connecting(false);
        if (reconnectTimer !== null) {
            clearTimeout(reconnectTimer);
            reconnectTimer = null;
        }
        if (overlayTimer !== null) {
            clearTimeout(overlayTimer);
            overlayTimer = null;
        }
        // Close the dead socket so no further frames arrive (the message handler also drops them via the
        // sessionExpired guard) and the close→scheduleReconnect path early-returns on sessionExpired.
        try {
            deliberateClose = true;
            if (conn) conn.close(1000, "session-expired");
        } catch (e) {
            // ignore
        }
        showOverlay();
        // Under `dotnet watch` an unknown session is almost always the app having just restarted for
        // an edit hot reload could not apply — the fresh process has no memory of this session id.
        // Say that, and get back on screen quickly. The rare genuine expiry resolves the same way (a
        // reload), just sooner. Production keeps the 4s grace and the accurate wording.
        setOverlayMessage(devMode
            ? "Server restarted — reloading…"
            : connectionText(T_TIMED_OUT));
        setRetryButton(connectionText(T_RELOAD));
        setTimeout(function () { location.reload(); },
            devMode ? DEV_RESTART_RELOAD_MS : SESSION_EXPIRED_RELOAD_MS);
    }

    // Toggle the overlay's manual action button. Pass a label to show it, or null to hide it. A single
    // click handler routes to retryNow(), which reloads when the session has expired and otherwise
    // forces an immediate reconnect.
    function setRetryButton(label: string | null): void {
        const btn = overlay.querySelector<HTMLElement>(".rask-overlay__retry");
        if (!btn) return;
        if (label) {
            btn.textContent = label;
            btn.hidden = false;
        } else {
            btn.hidden = true;
        }
    }

    function installOverlay() {
        // data-rask-managed tells rask-morph.js's diff to treat this node as
        // invisible — these are framework-managed siblings of the server-rendered
        // tree and would otherwise get trimmed on the first morph that doesn't
        // include them. data-rask-overlay is just a query selector tag.
        const style = document.createElement("style");
        style.setAttribute("data-rask-overlay", "");
        style.setAttribute("data-rask-managed", "");
        style.textContent =
            ".rask-overlay{position:fixed;inset:0;background:rgba(20,20,20,.45);" +
            "display:none;align-items:center;justify-content:center;z-index:2147483647;" +
            "font:14px/1.4 system-ui,-apple-system,Segoe UI,sans-serif;color:#fff;" +
            "backdrop-filter:blur(2px);-webkit-backdrop-filter:blur(2px);}" +
            ".rask-overlay[data-show]{display:flex;}" +
            ".rask-overlay__card{background:rgba(0,0,0,.7);padding:18px 22px;border-radius:8px;" +
            "display:flex;align-items:center;gap:12px;box-shadow:0 8px 24px rgba(0,0,0,.3);}" +
            ".rask-overlay__spinner{width:16px;height:16px;border:2px solid rgba(255,255,255,.3);" +
            "border-top-color:#fff;border-radius:50%;animation:rask-spin .8s linear infinite;}" +
            "@keyframes rask-spin{to{transform:rotate(360deg);}}" +
            ".rask-overlay__retry{margin-left:6px;padding:6px 12px;border:1px solid rgba(255,255,255,.4);" +
            "background:rgba(255,255,255,.12);color:#fff;border-radius:6px;font:inherit;cursor:pointer;}" +
            ".rask-overlay__retry:hover{background:rgba(255,255,255,.24);}" +
            ".rask-overlay__retry[hidden]{display:none;}";
        document.head.appendChild(style);

        const el = document.createElement("div");
        el.className = "rask-overlay";
        el.setAttribute("data-rask-managed", "");
        el.setAttribute("aria-live", "polite");
        el.setAttribute("aria-hidden", "true");
        // Built via DOM APIs rather than innerHTML: the markup is static and
        // framework-owned, but constructing it avoids the only innerHTML write on a
        // non-<template> path, which keeps the runtime clean under a strict CSP / lint.
        const card = document.createElement("div");
        card.className = "rask-overlay__card";
        const spinner = document.createElement("span");
        spinner.className = "rask-overlay__spinner";
        spinner.setAttribute("aria-hidden", "true");
        const msg = document.createElement("span");
        msg.className = "rask-overlay__msg";
        msg.textContent = connectionText(T_RECONNECTING);
        // Manual action button — hidden until the reconnect escalates (Retry now) or the session
        // expires (Reload). One handler routes both via retryNow().
        const retry = document.createElement("button");
        retry.className = "rask-overlay__retry";
        retry.type = "button";
        retry.hidden = true;
        retry.addEventListener("click", function () { retryNow(); });
        card.appendChild(spinner);
        card.appendChild(msg);
        card.appendChild(retry);
        el.appendChild(card);
        document.documentElement.appendChild(el);
        return el;
    }

    function showOverlay() {
        if (overlayTimer !== null) {
            clearTimeout(overlayTimer);
            overlayTimer = null;
        }
        overlay.setAttribute("data-show", "");
        overlay.setAttribute("aria-hidden", "false");
        setInert(true);
        updateOverlayState();
    }

    function hideOverlay() {
        if (overlayTimer !== null) {
            clearTimeout(overlayTimer);
            overlayTimer = null;
        }
        overlay.removeAttribute("data-show");
        overlay.setAttribute("aria-hidden", "true");
        setRetryButton(null);
        setInert(false);
    }

    // A regained network connection should collapse the backoff wait and try to reconnect now, rather
    // than sitting out the remaining delay. It does NOT reset the attempt counter (a flapping connection
    // must keep backing off) and relies on connect()'s single-flight guard so it can't spawn a second
    // socket while one is already in flight. The offline transition just refreshes the overlay copy.
    if (typeof window !== "undefined" && window.addEventListener) {
        // Not on `persisted`: a page going into the back/forward cache is coming back, and its session with it.
        window.addEventListener("pagehide", function (e: PageTransitionEvent) {
            if (e.persisted) return;
            if (httpConn && conn === httpConn) httpConn.leave();
        });
        window.addEventListener("online", function () {
            if (open || sessionExpired || hibernated) return;
            if (reconnectTimer !== null) {
                clearTimeout(reconnectTimer);
                reconnectTimer = null;
            }
            connect();
            updateOverlayState();
        });
        window.addEventListener("offline", function () {
            if (overlay.hasAttribute("data-show")) updateOverlayState();
        });
    }

    // Slow-link pending-action indicator. A handler event (click/input/change/submit)
    // is tagged with a monotonic seq; the server replies {type:"ack",seq} once it has
    // processed the dispatch — crucially even when the render dedupes and ships no frame.
    // If no ack lands within PENDING_LATENCY_MS we surface a thin top-of-viewport bar (rask-progress.ts, shared
    // with the WASM host) so a high-latency user sees that their action registered; it clears when the matching
    // (or any later) ack arrives. A hard timeout backstops a genuinely lost frame. This
    // is distinct from — and sits one z-index below — the full reconnect overlay above.
    const PENDING_LATENCY_MS = PROGRESS_DELAY_MS;
    const PENDING_HARD_TIMEOUT_MS = 10000;
    let seqCounter = 0;
    let outstandingSeq = 0;
    let ackedSeq = 0;
    let pendingTimer: ReturnType<typeof setTimeout> | null = null;
    let pendingHardTimer: ReturnType<typeof setTimeout> | null = null;
    let pendingVisible = false;

    // Navigation reuses the same top progress bar as a handler round-trip, tracked separately so a slow
    // route render surfaces progress even though a `navigate` frame carries no handler seq/ack. The bar
    // stays up while EITHER a handler seq or a navigation is outstanding (see hideBarIfIdle).
    let navInFlight = false;
    // What the hooks are told when the navigation's page is on screen (rask-owned.ts, `awaiting`).
    let navAnswered: (() => void) | null = null;
    let navBarTimer: ReturnType<typeof setTimeout> | null = null;
    let navHardTimer: ReturnType<typeof setTimeout> | null = null;
    // Polite live region that announces the new page on a navigation (keyboard/SR users get told the route
    // changed; the visible bar alone is silent to assistive tech). Shared with the WASM host (rask-route-focus.ts).
    installRouteAnnouncer();

    function beginNav() {
        navInFlight = true;
        if (navAnswered) navAnswered();
        navAnswered = awaiting();
        if (navBarTimer === null && !pendingVisible) {
            navBarTimer = setTimeout(showPendingBar, PENDING_LATENCY_MS);
        }
        // Backstop, mirroring the handler forcePendingTimeout: if no navigation reply ever arrives (the
        // route render threw server-side and sent no frame, or deduped to nothing), settle so the bar
        // can't wedge navigation AND every subsequent handler round-trip.
        if (navHardTimer !== null) {
            clearTimeout(navHardTimer);
        }
        navHardTimer = setTimeout(endNav, PENDING_HARD_TIMEOUT_MS);
    }

    function endNav() {
        navInFlight = false;
        if (navAnswered) {
            navAnswered();
            navAnswered = null;
        }
        if (navHardTimer !== null) {
            clearTimeout(navHardTimer);
            navHardTimer = null;
        }
        hideBarIfIdle();
    }

    // Retire the progress bar only when nothing needs it — a handler round-trip (ackedSeq < outstandingSeq)
    // or an in-flight navigation keeps it visible.
    function hideBarIfIdle() {
        if (ackedSeq < outstandingSeq || navInFlight) {
            return;
        }

        if (navBarTimer !== null) {
            clearTimeout(navBarTimer);
            navBarTimer = null;
        }

        hidePendingBar();
    }

    function stampSeq(payload: Record<string, unknown>): Record<string, unknown> | undefined {
        // Only genuine handler events get a seq: they carry an `id` and dispatch through
        // the server's handler chain, which acks the seq. jsResult also carries an id but
        // is an interop reply (not a handler) — exclude it; navigate/dotNetInvoke/hello
        // carry no id and so are excluded too.
        if (!payload || payload.id == null || payload.type === "jsResult") return payload;
        payload.seq = ++seqCounter;
        outstandingSeq = seqCounter;
        awaitedBySeq.set(seqCounter, awaiting());
        if (pendingTimer === null && !pendingVisible) {
            pendingTimer = setTimeout(showPendingBar, PENDING_LATENCY_MS);
        }
        if (pendingHardTimer !== null) clearTimeout(pendingHardTimer);
        pendingHardTimer = setTimeout(forcePendingTimeout, PENDING_HARD_TIMEOUT_MS);
    }

    function satisfySeq(s: number): void {
        if (typeof s !== "number") return;
        if (s > ackedSeq) ackedSeq = s;
        settleLoading(ackedSeq, s);
        if (ackedSeq >= outstandingSeq) clearPending();
    }

    function clearPending() {
        if (pendingTimer !== null) {
            clearTimeout(pendingTimer);
            pendingTimer = null;
        }
        if (pendingHardTimer !== null) {
            clearTimeout(pendingHardTimer);
            pendingHardTimer = null;
        }
        // A navigation may still need the bar even though this handler round-trip settled.
        hideBarIfIdle();
    }

    function resetPending() {
        // On disconnect the reconnect overlay takes over; drop the bar and treat every
        // outstanding handler AND any in-flight navigation as settled so a pre-drop seq/nav
        // can't wedge the next session.
        ackedSeq = outstandingSeq = seqCounter;
        navInFlight = false;
        if (navAnswered) {
            navAnswered();
            navAnswered = null;
        }
        answerUpTo(seqCounter);
        clearPending();
        // A submit is sent again on the next connection and answered there: its form stays held, and says so, until then.
        for (const [seq, ticket] of loadingBySeq) {
            if (!ticket.lasting) loadingBySeq.delete(seq);
        }
        endAllLoading();
        for (const upload of uploadBySeq.values()) upload.end();
        uploadBySeq.clear();
    }

    // What the hooks wait on per handler seq (rask-owned.ts, `awaiting`): told when the render answering it is on
    // the page, which is later than its ack when that render is still in the queue.
    const awaitedBySeq = new Map<number, () => void>();

    // Each submit in flight, as it was pressed (rask-first-invalid.ts): looked at again once its render is on the page.
    const submitBySeq = new Map<number, SubmitWatch>();

    function answerUpTo(seq: number): void {
        answered(seq);
        for (const [each, done] of awaitedBySeq) {
            if (each > seq) continue;
            awaitedBySeq.delete(each);
            done();
        }
        for (const [each, watch] of submitBySeq) {
            if (each > seq) continue;
            submitBySeq.delete(each);
            submitAnswered(watch);
        }
    }

    // The control waiting on each handler seq (rask-loading.ts). The server runs one session's handlers in
    // order and acks each after its render, so an ack for seq N means every seq up to N is done.
    const loadingBySeq = new Map<number, LoadingTicket>();

    // Marks `owner`'s control, and the scope around it, as waiting on the dispatch `payload` just became.
    // Nothing to mark when the send was suppressed (no seq) or neither is there.
    function trackLoading(owner: Element | null, payload: Record<string, unknown>): void {
        if (typeof payload.seq !== "number") return;
        const ticket = beginLoading(loadingTarget(owner), owner);
        if (ticket) loadingBySeq.set(payload.seq, ticket);
    }

    // Marks the field a typed or chosen value came from, until the ack of the event that carries it.
    function trackField(payload: Record<string, unknown>): void {
        if (typeof payload.seq !== "number") return;
        const ticket = beginLoading(fieldTarget(payload), null, false);
        if (ticket) loadingBySeq.set(payload.seq, ticket);
    }

    // The form each submit seq holds (rask-submitting.ts), released by the same ack.
    const formBySeq = new Map<number, FormHold>();

    function settleForms(upTo: number): void {
        for (const [seq, hold] of formBySeq) {
            if (seq > upTo) continue;
            formBySeq.delete(seq);
            releaseForm(hold);
        }
    }

    // upTo: what counts as answered, everything sent before a drop among it; acked: what the server did answer, which is
    // all a submit goes by.
    function settleLoading(upTo: number, acked: number): void {
        for (const [seq, ticket] of loadingBySeq) {
            if (seq > (ticket.lasting ? acked : upTo)) continue;
            loadingBySeq.delete(seq);
            endLoading(ticket);
        }
        for (const [seq, upload] of uploadBySeq) {
            if (seq > upTo) continue;
            uploadBySeq.delete(seq);
            upload.end();
        }
    }

    // The file input sending under each handler seq (rask-upload.ts): its mark stays from the moment the files
    // are chosen, through the POST that carries them, until the handler that receives them has rendered.
    const uploadBySeq = new Map<number, Upload>();

    function trackUpload(upload: Upload, payload: Record<string, unknown>): void {
        if (typeof payload.seq === "number") uploadBySeq.set(payload.seq, upload);
        else upload.end();
    }

    function forcePendingTimeout() {
        // Backstop: no ack came back for an outstanding handler (lost frame or a hung
        // handler). Settle and hide rather than leave the bar wedged.
        ackedSeq = outstandingSeq = seqCounter;
        answerUpTo(seqCounter);
        clearPending();
    }

    function showPendingBar() {
        pendingTimer = null;
        pendingVisible = true;
        showProgress();
    }

    function hidePendingBar() {
        pendingVisible = false;
        hideProgress();
    }

    // Parks a first-render Rask.X invoke until the head's assets have settled and window.Rask.X exists
    // (rask-head-assets, shared with the WASM runtime).
    const invokeGate = createInvokeGate<RaskFrameJsInvoke>(inv => inv.identifier, forceDispatchJsInvoke);

    // Reset scroll on forward navigation only (history.action "push" — a nav-link click
    // or Navigator.Navigate). "replace" (Back/Forward popstate, SetQuery, auth redirect)
    // is left to the browser's native scroll restoration. When the intercepted link
    // carried a "#fragment" matching an element, scroll there instead of the top.
    // Call this only after the new body has committed so the anchor target exists.
    function applyNavScroll(history: RaskFrameReply["history"]): void {
        // A navigation reply committed (push or replace) — retire the loading bar. Only when `history`
        // is present: an out-of-band / non-nav frame (no history) must NOT clear an in-flight nav's bar.
        if (history && navInFlight) {
            endNav();
        }

        // The fragment is a forward navigation's only: one that replaced its entry leaves the scroll to the browser.
        const hash = history && history.action !== "replace" ? _pendingScrollHash : "";
        _pendingScrollHash = "";
        // Scroll to the top or the link's fragment, focus into the new page and announce it (rask-route-focus.ts).
        navigationShown(history, hash);
    }

    // Diff-mode render application (wire format matches LivePayload.BuildPayloadUtf8Diff).
    // The head rides the payload as a <head> fragment (user Head contributions are collected
    // + spliced server-side, so they're not in the frame stream). Morph the head FIRST —
    // keyed reconciliation (data-rask-key) keeps unchanged scoped-CSS links — and when it
    // adds a not-yet-applied scoped stylesheet, defer the body ops until it applies so the
    // swapped body never paints unstyled (FOUC). Returns the wait Promise so _renderQueue
    // holds the next message until the body has committed.
    function applyDiffReply(data: RaskFrameReply): unknown {
        const applyBody = () => {
            // Each op carries a Path (childNodes indices from the document root) and an
            // op-specific payload.
            const devtools = window.__raskDevtoolsHook;
            const startedAt = devtools ? performance.now() : 0;
            pageApplied(data);
            catchUpOwed = false;
            applyDiff((data.ops ?? []) as DiffOp[], Array.isArray(data.names) ? data.names : undefined);
            if (devtools) devtools.commit(data, startedAt);
            if (data.history && typeof data.history.url === "string") {
                writeEntry(prependBase(data.history.url), data.history.action === "replace", _pendingScrollHash);
            }
            applyNavScroll(data.history);
            // Re-scan so newly-added scoped <script>/<link> feed the Rask.* invoke gate, then dispatch
            // anything that is now unblocked.
            invokeGate.scanHeadAssets();
            invokeGate.drain();
            // Fire-and-forget IJSRuntime invokes ride the diff payload too (e.g. a
            // scoped-JS OnRenderedAsync hook); dispatch them via the shared loop so the
            // per-namespace deferral inside dispatchJsInvoke keeps working.
            applyFrameInvokes(data, dispatchJsInvoke);
            if (typeof window.raskAfterMorph === "function") window.raskAfterMorph();
        };
        if (typeof data.head === "string") {
            const freshHead = new DOMParser().parseFromString(data.head, "text/html").head;
            if (freshHead) {
                morph(document.head, freshHead);
                const wait = waitForUnappliedHeadCss();
                if (wait) return wait.then(() => window.__raskVt.run(applyBody));
            }
        }
        return window.__raskVt.run(applyBody);
    }

    // Full-document render application: morph the whole <html> element so head changes
    // (title, per-page Head asset contributions, scoped-css/scoped-js hash bumps) propagate
    // with the body. A newly mounted component's scoped <link> rides this path too — and the
    // single morph would insert it alongside the styled body it applies to, painting unstyled
    // for a beat (FOUC). So preloadNewHeadStylesheets first appends + awaits a clone of each
    // new scoped stylesheet; the morph then matches the clone by data-rask-key (kept, not
    // duplicated) and the body it paints is already styled. Returns the wait Promise so
    // _renderQueue holds the next message until the body has committed.
    function applyFullReply(data: RaskFrameReply): unknown {
        let freshHtml = null;
        if (typeof data.html === "string") {
            const doc = new DOMParser().parseFromString(data.html, "text/html");
            freshHtml = doc.documentElement;
        }

        const commit = () => {
            if (freshHtml) {
                const devtools = window.__raskDevtoolsHook;
                const startedAt = devtools ? performance.now() : 0;
                pageApplied(data);
                morph(document.documentElement, freshHtml, catchUpOwed);
                catchUpOwed = false;
                if (devtools) devtools.commit(data, startedAt);
                root = document.querySelector("[data-rask-root]") || root;
                // Every full frame re-stamps data-rask-root, so this is where a rebuilt session's NEW
                // id arrives — the server answered our hello by building a fresh session around the
                // resume record rather than by finding the one we asked for. Following the document
                // keeps the next reconnect pointed at the session we actually have; without it we would
                // keep claiming an id no server will ever know again.
                const stamped = root && root.getAttribute("data-rask-root");
                if (stamped) sessionId = stamped;
                // Pick up any newly-inserted Head-declared external assets (e.g., a
                // page-specific Script in Component.Head) so their load events feed the gate.
                invokeGate.scanHeadAssets();
            }
            if (data.history && typeof data.history.url === "string") {
                writeEntry(prependBase(data.history.url), data.history.action === "replace", _pendingScrollHash);
            }
            applyNavScroll(data.history);
            applyFrameInvokes(data, dispatchJsInvoke);
            // dotNetResult: reply to a JS-initiated DotNet.invokeMethodAsync call, routed by
            // the DotNet shim's pending-call table to resolve/reject the matching JS Promise.
            if (data.type === "dotNetResult" && typeof data.callId === "string") {
                window.DotNet._endInvokeDotNet?.(data as never);
            }
            if (typeof window.raskAfterMorph === "function") window.raskAfterMorph();
            // Out-of-band frames carry no html — process supplemental fields and bail.
            if (data.type === "dotNetResult" && typeof data.callId === "string"
                && typeof data.html !== "string") {
                window.DotNet._endInvokeDotNet?.(data as never);
                return;
            }
            if (data.auth && typeof data.auth.ticket === "string") {
                redeemAuthTicket(data.auth);
            }
            if (data.download && typeof data.download.url === "string"
                && typeof data.download.filename === "string") {
                triggerDownload(data.download.url, data.download.filename);
            }
        };

        // FOUC guard: preload any new scoped stylesheet the incoming document adds so the
        // morph below paints the styled body only once its sheet has applied (see
        // preloadNewHeadStylesheets). Returns null — and we commit synchronously, at today's
        // timing — when the render mounts no new scoped CSS.
        if (freshHtml) {
            const wait = preloadNewHeadStylesheets(freshHtml);
            if (wait) return wait.then(() => window.__raskVt.run(commit));
        }
        return window.__raskVt.run(commit);
    }

    // Initial sweep of the head the server's first GET sent. Not marked parser-inserted, unlike WASM's: this
    // runtime is a classic script that runs BEFORE the head's deferred scoped scripts execute, so their load
    // events are still to come. Assets a morph adds are picked up after it.
    invokeGate.scanHeadAssets();

    // The events one task produces leave as one frame (rask-batch.ts), which the server answers with a single
    // render. Anything else goes at once, behind what was waiting, so nothing overtakes an earlier event.
    const events = eventBatch(transmit);

    function send(payload: unknown): void {
        if (suppressEvents) return;
        // What the reader typed or chose and has not been sent goes first, whatever this is: a click, a
        // submit, a key, a navigation, an event a behaviour hook raised (rask-input.ts). It joins the frame
        // this event leaves in, ahead of it.
        sendTypedFirst(payload);
        // Stamped now, not when the frame leaves: the caller reads the seq as soon as this returns.
        stampSeq(payload as Record<string, unknown>);
        // A field whose value just left waits on its answer as a pressed button does (rask-loading.ts).
        trackField(payload as Record<string, unknown>);
        if (isHandlerEvent(payload)) {
            void events.add(payload);
            return;
        }
        events.flush();
        transmit(payload);
    }

    function transmit(frame: unknown): void {
        const msg = JSON.stringify(frame);
        const devtools = window.__raskDevtoolsHook;
        if (devtools) devtools.send(frame, new TextEncoder().encode(msg).length);
        // Nothing leaves while it is in doubt who the browser is now (rask-auth-watch.ts).
        const seq = newestSeq(frame);
        if (open && conn && conn.isOpen && !authWatch.holds()) put(msg, seq);
        else queue.push({message: msg, seq});
    }

    // Front-end code loaded as a separate module cannot see `send` in this scope — but it must not open
    // a channel of its own either. Going through this one is what gets its events the same guarantees
    // every DOM handler already has: sequence stamping, the queue-while-reconnecting, and the
    // suppression window during an auth redirect.
    globalThis.__raskHost = globalThis.__raskHost || {};
    globalThis.__raskHost.send = send;
    globalThis.__raskHost.navigate = (href: string, replace?: boolean) => {
        const url = inAppUrl(href);
        if (url) navigate(url, replace === true);
        else console.error(`[Rask] navigate: "${href}" is not a URL of this app, so nothing navigated.`);
    };

    function redeemAuthTicket(auth: { ticket?: string; returnUrl?: string; load?: boolean }): void {
        suppressEvents = true;
        // The server drops what follows a sign-in, and so does the next connection.
        unacked.forget();
        // Nothing answers a submit that was let go of: the forms, and what says they wait, are let go too.
        settleLoading(seqCounter, seqCounter);
        formBySeq.clear();
        releaseAllForms();
        // The imminent socket close + reconnect is an auth step — show "Authenticating…" up front
        // so the user never sees "Reconnecting…" for a deliberate sign-in/out.
        authInProgress = true;
        setOverlayMessage(connectionText(T_AUTHENTICATING));
        showOverlay();
        fetch(prependBase("/_rask/auth/redeem"), {
            method: "POST",
            headers: {"content-type": "application/json"},
            body: JSON.stringify({ticket: auth.ticket, session: sessionId}),
            credentials: "same-origin"
        }).then((res) => {
            // This tab changed the browser's credential: the others ask about it before their next frame.
            authChannel?.postMessage(1);
            // A sign-in into the session cookie loads its page under it, with no reconnect to race it (the server
            // checked the address is local); a refused one reloads, as whatever the cookie now says.
            if (auth.load) {
                if (res.ok) location.replace(prependBase(auth.returnUrl || "/"));
                else location.reload();
                return;
            }
            try {
                deliberateClose = true;
                if (conn) conn.close(1000, "auth-refresh");
            } catch (e) {
            }
        }).catch((err) => {
            try {
                console.error("Rask auth redeem failed:", err);
            } catch (e) {
            }
            // Fallback: a full reload picks up whatever cookie state is current.
            location.reload();
        });
    }

    function inRoot(el: Node | null): boolean {
        return !!root && !!el && root.contains(el);
    }

    // Install the host contract before anything can dispatch. Both are hoisted function
    // declarations, so this runs before the listeners below are even bound.
    //
    // Not optional and not merely tidy: the shared modules call send/inRoot through this indirection,
    // and rask-host.ts's default throws rather than silently dropping events. Leaving the import
    // unreferenced would additionally let esbuild elide rask-host.ts from the bundle.
    setHost({send, inRoot});

    // The behaviour hooks are a script of their own beside this one, loaded when the page first asks for one
    // (rask-hook-loader.ts). `currentScript` is this script only while it first runs, which is now; the
    // sibling keeps this script's `?v=`, which names both of them, and its nonce.
    const self = document.currentScript as HTMLScriptElement | null;
    if (self && self.src) {
        // This tag is a child of the render root, so a navigation to a page with more or fewer top-level
        // nodes moves it — and a morph moves a node by putting it back, which for a script means running it.
        keepRuntimeScript(self);
        loadHooksOnDemand(self.src.replace(/rask\.js(?=\?|$)/, "rask-hooks.js"), self.nonce);
    }

    document.addEventListener("click", (e) => {
        const url = navLinkClick(e);
        if (url) navigate(url, false);
    });

    // One in-app navigation, whoever asked: a click on a nav link, or front-end code through the bridge.
    function navigate(url: URL, replace: boolean): void {
        // A form with unsaved edits (ConfirmLeave): the reader stays, or is being asked and this runs again.
        if (!mayLeave(() => navigate(url, replace))) return;
        // Stash the "#fragment" so applyNavScroll can scroll to the anchor once the new page commits
        // (the fragment is not sent to the server).
        _pendingScrollHash = url.hash || "";
        beginNav();
        send(replace
            ? {type: "navigate", path: stripBase(url.pathname), query: url.search, replace: true}
            : {type: "navigate", path: stripBase(url.pathname), query: url.search});
    }

    addressShown();
    window.addEventListener("popstate", () => {
        // A move between #fragments of this page is the browser's alone (rask-fragment.ts).
        if (onlyFragmentMoved()) return;
        // Its page is announced when it arrives, though Back and Forward leave focus and scroll where they are.
        backOrForward();
        beginNav();
        send({type: "navigate", path: stripBase(location.pathname), query: location.search, replace: true});
    });

    document.addEventListener("click", (e) => {
        const t = handlerClick(e);
        if (!t) return;
        // The click's PointerEvent, in MDN's fields (rask-dom-payload.ts).
        const payload = namesItsQuestion(raskDomPayload(e, "click"));
        payload.id = t.getAttribute("data-rask-on-click");
        payload.type = "click";
        tell(t, "click", () => send(payload));
        trackLoading(t, payload);
    });

    document.addEventListener("change", (e) => {
        const t = closestFrom(e.target, "[data-rask-on-change], [data-rask-on-files]");
        if (!t || !inRoot(t)) return;
        const asInput = t.tagName === "INPUT" ? t as HTMLInputElement : null;
        if (asInput && asInput.type === "file" && asInput.hasAttribute("data-rask-on-files")) {
            const files = asInput.files;
            if (!files || files.length === 0) return;
            const upload = beginUpload(asInput);
            uploadFiles(files, upload).then((metas) => {
                const payload: Record<string, unknown> = {id: t.getAttribute("data-rask-on-files"), type: "files", files: metas};
                send(payload);
                trackUpload(upload, payload);
            }).catch((err) => {
                upload.end();
                console.error("Rask: file upload failed", err);
            });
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

    // An XMLHttpRequest rather than fetch(): it is the one request the platform reports the BODY's progress
    // for, and how far the files have gone is what `upload` shows.
    function uploadFiles(files: FileList, upload?: Upload): Promise<unknown> {
        const fd = new FormData();
        for (let i = 0; i < files.length; i++) {
            fd.append(`f${i}`, files[i], files[i].name);
            fd.append(`f${i}__lastModified`, String(files[i].lastModified || 0));
        }
        return new Promise<unknown>((resolve, reject) => {
            const xhr = new XMLHttpRequest();
            xhr.open("POST", prependBase("/_rask/upload"));
            xhr.setRequestHeader("rask-session", sessionId ?? "");
            xhr.responseType = "json";
            if (upload) {
                xhr.upload.onprogress = (e) => {
                    if (e.lengthComputable) upload.progress(e.loaded, e.total);
                };
            }
            xhr.onload = () => {
                if (xhr.status < 200 || xhr.status >= 300) {
                    reject(new Error(`upload failed: ${xhr.status}`));
                    return;
                }
                const json = xhr.response as { files?: unknown } | null;
                resolve(json && Array.isArray(json.files) ? json.files : []);
            };
            xhr.onerror = xhr.onabort = () => reject(new Error("upload failed: network"));
            xhr.send(fd);
        });
    }

    function triggerDownload(url: string, filename: string): void {
        // url is framework-built (/_rask/download/...); resolve + reject anything
        // that isn't same-origin so a javascript:/cross-origin href can never land here.
        let resolved;
        try {
            resolved = new URL(url, location.href);
        } catch (_) {
            return;
        }
        if (resolved.origin !== location.origin) return;
        const a = document.createElement("a");
        a.href = resolved.href;
        a.download = filename;
        a.style.display = "none";
        document.body.appendChild(a);
        a.click();
        setTimeout(() => {
            try {
                document.body.removeChild(a);
            } catch (_) {
            }
        }, 0);
    }

    watchGestures(document);
    watchPresses(document);
    document.addEventListener("submit", (e) => {
        const t = closestFrom(e.target, "[data-rask-on-submit]");
        if (!t || !inRoot(t)) return;
        e.preventDefault();
        // A form or a button that asks first (`.Confirm`, rask-confirm.ts), before anything is held or sent; a
        // form already submitting drops the submit without asking.
        if (isSubmitting(t) || repeatsGesture() || !submitConfirmed(t, (e as SubmitEvent).submitter ?? null)) return;
        // A form already submitting takes no second submit, and this one is held until the server is done
        // with it: from the press, so the files uploading first are waited on too (rask-submitting.ts).
        const hold = holdForm(t);
        if (!hold) return;
        // Where focus was at the press, and what the form had refused: a refusal takes the reader to the first
        // invalid field once its render is on the page (rask-first-invalid.ts).
        const watch = watchSubmit(t);
        // The form's own button shows the wait: it is what was pressed. Enter in a field submits through the
        // form's default button, which the browser reports as the submitter too.
        const submitter = loadingTarget((e as SubmitEvent).submitter ?? null);
        const ticket = beginLoading(submitter, (e as SubmitEvent).submitter ?? t, true, true);
        // Busy from the press (rask-busy.ts): the event's own hold is taken only as its frame goes out, after any
        // files have uploaded, and a test waiting on the page must not find it idle meanwhile.
        const uploading = busy();
        submitForm(t as HTMLFormElement).then(
            (payload) => {
                uploading();
                if (typeof payload.seq !== "number") {
                    endLoading(ticket);
                    releaseForm(hold);
                    return;
                }
                if (ticket) loadingBySeq.set(payload.seq, ticket);
                formBySeq.set(payload.seq, hold);
                submitBySeq.set(payload.seq, watch);
            },
            (err: unknown) => {
                uploading();
                endLoading(ticket);
                releaseForm(hold);
                console.error("Rask: submit failed", err);
            });
    });

    // Resolves with the payload it sent, once any files have uploaded and the frame has gone out.
    async function submitForm(form: HTMLFormElement): Promise<Record<string, unknown>> {
        const obj: Record<string, unknown> = Object.create(null); // a field may be called what every object has
        const fileInputs = form.querySelectorAll<HTMLInputElement>('input[type="file"][name]');
        const pending: Promise<void>[] = [];
        const fileFields: Record<string, unknown> = {};
        for (const input of fileInputs) {
            if (!input.files || input.files.length === 0) continue;
            pending.push(uploadFiles(input.files).then((metas) => {
                fileFields[input.name] = metas;
            }));
        }
        return Promise.all(pending).then(() => {
            const fd = new FormData(form);
            fd.forEach((v, k) => {
                // File parts are carried by fileFields above, under a ref rather than inline.
                if (typeof v !== "string") return;
                obj[k] = k in obj ? ([] as unknown[]).concat(obj[k], v) : v; // several boxes ticked under one name
            });
            if (Object.keys(fileFields).length > 0) obj.__files = fileFields;
            const payload: Record<string, unknown> = {
                id: form.getAttribute("data-rask-on-submit"), type: "submit", form: obj
            };
            send(payload);
            return payload;
        });
    }

    // ----- IJSRuntime global-JS dispatcher -----------------------------------
    // The dispatcher itself is shared (rask-js-invoke.ts); this host only parks an invoke behind the
    // head-asset gate and ships its outcome back as a jsResult frame.

    function dispatchJsInvoke(inv: RaskFrameJsInvoke): void {
        if (!inv || typeof inv.identifier !== "string" || typeof inv.id !== "number") return;
        jsCallsRunning++;
        // Hold scoped-JS invokes until (a) every user-Head-declared CDN dep has loaded AND
        // (b) the per-component <script src="/_rask/a/{hash}.js"> has executed (so
        // window.Rask.{TypeName} exists). The polling tick wakes parked invokes when the
        // namespace appears, or surfaces the original "Could not find" after the 5s timeout.
        if (invokeGate.park(inv)) return;
        forceDispatchJsInvoke(inv);
    }

    function forceDispatchJsInvoke(inv: RaskFrameJsInvoke): void {
        // The id goes back on the wire EXACTLY as it arrived. It is the server's key for the pending
        // .NET task, and String()-ing it — which the type of sendJsResult's parameter invited —
        // changes a number into a string that matches nothing: the awaiting InvokeAsync never
        // completes, and the session dies on the unmatched result rather than reporting anything.
        const taskId = inv.id;
        invokeJs(
            inv.identifier,
            (typeof inv.argsJson === "string") ? inv.argsJson : "[]",
            (typeof inv.resultType === "number") ? inv.resultType : 0,
            (typeof inv.targetInstanceId === "number") ? inv.targetInstanceId : 0,
            (success, result, error) => {
                jsCallsRunning--;
                sendJsResult(taskId, success, result, error);
            });
    }

    /**
     * Ships an invoke's outcome back, keyed by the id the server sent.
     *
     * `id` is deliberately as wide as the frame's own: the server decides what a task id is, and this
     * only has to hand the same value back. Narrowing it here would push a conversion onto the call
     * site, which is exactly how the wire value stopped matching once already.
     */
    function sendJsResult(
        id: string | number, success: boolean, result: unknown, error?: string): void {
        const msg: {
            type: string;
            id: string | number;
            success: boolean;
            result?: unknown;
            error?: string;
        } = {type: "jsResult", id, success};
        if (success) {
            msg.result = result;
        } else {
            msg.error = error || "JS invocation failed";
        }
        // The server asked, and is answered: not the reader's doing.
        unasked(() => send(msg));
    }

    // ----- DotNet shim (window.DotNet) --------------------
    // [JSInvokable] callbacks. JS code calls `DotNet.invokeMethodAsync("MyApp",
    // "MyMethod", arg1, arg2)`; we serialise args, ship a dotNetInvoke message,
    // and resolve the returned Promise when the server replies with dotNetResult.
    const dotNetPending = new Map<string, { resolve: (v: never) => void; reject: (e: Error) => void }>();
    let nextDotNetCallId = 1;

    window.DotNet = window.DotNet || {
        invokeMethodAsync(assemblyName, methodIdentifier, ...args) {
            const callId = String(nextDotNetCallId++);
            return new Promise((resolve, reject) => {
                dotNetPending.set(callId, {resolve, reject});
                // Code calling code — a sensor's reading, a script's callback, a result coming back — and no
                // event of the page: nothing rides ahead of it, as nothing does on the WASM host.
                unasked(() => send({
                    type: "dotNetInvoke",
                    callId,
                    assemblyName,
                    methodIdentifier,
                    argsJson: JSON.stringify(args)
                }));
            });
        },
        disposeJSObjectReferenceById,
        // A live object handed to .NET as an IJSObjectReference (a Rask.Web event's device), held until disposed of.
        createJSObjectReference,
        _endInvokeDotNet(msg: { callId: string; success: boolean; result?: unknown; error?: string }) {
            const pending = dotNetPending.get(msg.callId);
            if (!pending) return;
            dotNetPending.delete(msg.callId);
            if (msg.success) {
                pending.resolve(msg.result as never);
            } else {
                pending.reject(new Error(msg.error || "DotNet invocation failed"));
            }
        }
    };
})();
