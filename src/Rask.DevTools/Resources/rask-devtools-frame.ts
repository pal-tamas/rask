// The devtools panel's frame client on a WASM page. It runs inside the drawer's srcdoc iframe, in that document's own
// realm, and nowhere else: the panel's C# renders in the app's .NET runtime, the page posts each frame in, and this
// applies it to the iframe's document — the same diff and morph the WASM runtime applies to the page — and posts the
// panel's events back out.
//
// A frame client, not a second runtime: a same-origin iframe shares the page's main thread, so a second .NET boot would
// stall the app, and it would re-run the app's Program.cs besides.
//
// Deliberately smaller than rask.wasm.ts: the panel has no history, no scoped CSS or JS, no JS invokes and no downloads.

import {applyDiff, type DiffOp} from "../../Rask.Core/Resources/rask-dom.js";
import {flushInputsNow} from "../../Rask.Core/Resources/rask-input.js";
import {
    closestFrom,
    morph,
    raskChangeFrameValue,
    raskChangeFrameValues,
    raskNotePendingFormState,
} from "../../Rask.Core/Resources/rask-morph.js";
import {inRoot, setHost} from "../../Rask.Core/Resources/rask-host.js";
import {installPanelClient} from "./panel/panel-client.js";
import {CHANNEL, type FrameMessage} from "./rask-devtools-frame-protocol.js";

// For its side effect: the shared key, pointer, focus and drag listeners, bound to THIS document.
import "../../Rask.Core/Resources/rask-events.js";
// And the behaviour hooks, which a page loads as scripts of their own (rask-hook-loader.ts) and this frame has no
// loader for. What a kit component draws in the browser is drawn by them: without them a press on one of the panel's
// tabs selected nothing and told the panel nothing, since the tab itself no longer carries a click for the page.
import "../../Rask.Core/Resources/rask-hooks.js";
import "../../Rask.Core/Resources/rask-hooks/disclosure.js";
import "../../Rask.Core/Resources/rask-hooks/plot.js";
import "../../Rask.Core/Resources/rask-hooks/otp.js";
import "../../Rask.Core/Resources/rask-hooks/segments.js";
import "../../Rask.Core/Resources/rask-hooks/leave.js";
import "../../Rask.Core/Resources/rask-hooks/confirm-dialog.js";
import "../../Rask.Core/Resources/rask-hooks/carousel.js";
import "../../Rask.Core/Resources/rask-hooks/command.js";
import "../../Rask.Core/Resources/rask-hooks/time-list.js";
import "../../Rask.Core/Resources/rask-hooks/phone.js";
import "../../Rask.Core/Resources/rask-hooks/list.js";
import "../../Rask.Core/Resources/rask-hooks/own-pick.js";
import "../../Rask.Core/Resources/rask-hooks/color.js";
import "../../Rask.Core/Resources/rask-hooks/calendar.js";
import "../../Rask.Core/Resources/rask-hooks/skeleton.js";
import "../../Rask.Core/Resources/rask-hooks/scroll-edges.js";
import "../../Rask.Core/Resources/rask-hooks/nav-spy.js";
import "../../Rask.Core/Resources/rask-hooks/virtual.js";
import "../../Rask.Core/Resources/rask-hooks/bar.js";
import "../../Rask.Core/Resources/rask-hooks/pressed.js";
import "../../Rask.Core/Resources/rask-hooks/slider.js";
import "../../Rask.Core/Resources/rask-hooks/mask.js";
import "../../Rask.Core/Resources/rask-hooks/money.js";
import "../../Rask.Core/Resources/rask-hooks/toaster.js";
import "../../Rask.Core/Resources/rask-hooks/drawer.js";
import "../../Rask.Core/Resources/rask-hooks/navigation.js";
import "../../Rask.Core/Resources/rask-hooks/sidebar.js";
import "../../Rask.Core/Resources/rask-hooks/indeterminate.js";
import "../../Rask.Core/Resources/rask-hooks/resizable.js";
import "../../Rask.Core/Resources/rask-hooks/slides.js";
import "../../Rask.Core/Resources/rask-hooks/messages.js";
import "../../Rask.Core/Resources/rask-hooks/questionnaire.js";
import "../../Rask.Core/Resources/rask-hooks/chart.js";
import "../../Rask.Core/Resources/rask-hooks/dropzone.js";
import "../../Rask.Core/Resources/rask-hooks/shortcut.js";
import "../../Rask.Core/Resources/rask-hooks/rows.js";

const decoder = new TextDecoder();

// Frames apply strictly in order, as the page runtime's do.
let queue: Promise<void> = Promise.resolve();

function post(message: FrameMessage): void {
    // The page accepts only messages whose source is this frame's window, so the target origin adds nothing a srcdoc
    // frame could state reliably: it inherits the page's origin, but reports "null" in some browsers.
    window.parent.postMessage(message, "*");
}

function apply(bytes: Uint8Array): void {
    let reply: RaskFrameReply;
    try {
        reply = JSON.parse(decoder.decode(bytes)) as RaskFrameReply;
    } catch (e) {
        console.error("[Rask DevTools] the panel sent a frame that could not be read", e);
        return;
    }

    if (reply.kind === "diff" && Array.isArray(reply.ops)) {
        if (typeof reply.head === "string") {
            const head = new DOMParser().parseFromString(reply.head, "text/html").head;
            if (head) morph(document.head, head);
        }
        applyDiff(reply.ops as DiffOp[], Array.isArray(reply.names) ? reply.names : undefined);
        return;
    }

    if (typeof reply.html === "string" && reply.html.length > 0) {
        morph(document.documentElement, new DOMParser().parseFromString(reply.html, "text/html").documentElement);
    }
}

setHost({
    send: (payload: unknown) => post({channel: CHANNEL, kind: "event", payload}),
    inRoot: (el: Node | null) => !!el && !!document.body && document.body.contains(el),
});

window.addEventListener("message", (e: MessageEvent) => {
    // Only the page that made this frame may drive it.
    if (e.source !== window.parent) return;
    const data = e.data as Partial<FrameMessage> | null;
    if (!data || data.channel !== CHANNEL || data.kind !== "frame") return;
    const bytes = (data as {bytes?: unknown}).bytes;
    if (!(bytes instanceof Uint8Array)) return;
    queue = queue.then(() => apply(bytes), () => apply(bytes));
});

// Clicks and changes. The shared rask-events module forwards keys, pointers and the rest, but these two live in each
// host runtime (rask.ts, rask.wasm.ts), which this frame does not load — so without these a WASM panel's tabs, buttons,
// toggles and tree rows reached nothing. The panel has no forms to submit, links to navigate or files to pick, so this is
// the part of the runtimes' listeners it needs, built from the same shared helpers.
document.addEventListener("click", (e: MouseEvent) => {
    const t = closestFrom(e.target, "[data-rask-on-click]");
    if (!t || !inRoot(t)) return;
    e.preventDefault();
    flushInputsNow();
    post({
        channel: CHANNEL,
        kind: "event",
        payload: {
            id: t.getAttribute("data-rask-on-click"), type: "click",
            shiftKey: e.shiftKey, ctrlKey: e.ctrlKey, altKey: e.altKey, metaKey: e.metaKey,
        },
    });
});

document.addEventListener("change", (e: Event) => {
    const t = closestFrom(e.target, "[data-rask-on-change]");
    if (!t || !inRoot(t)) return;
    flushInputsNow();
    const field = t as HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement;
    const values = raskChangeFrameValues(field);
    raskNotePendingFormState(t);
    post({
        channel: CHANNEL,
        kind: "event",
        payload: {
            id: t.getAttribute("data-rask-on-change"), type: "change", value: raskChangeFrameValue(field),
            ...(values !== null ? {values} : {}),
        },
    });
});

// The page overlays' panel side, the shortcut forwarding among it — the same client the Server panel page loads.
installPanelClient({post, fromPage: e => e.source === window.parent});

post({channel: CHANNEL, kind: "ready"});
