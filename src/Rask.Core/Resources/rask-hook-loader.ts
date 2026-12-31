// The behaviour hooks load on demand.
//
// What an element asks of the runtime by carrying an attribute (https://rask.sh/docs/guides/element-refs/, "Behaviour hooks")
// is more than the runtime itself, and no page asks for all of it. The hooks are scripts of their own —
// rask-hooks.js, and one per component that alone needs it (rask-hook-table.ts) — and what every page loads is this
// file: the list of attributes that ask for each, one look at the page, and one observer for what is added later.
//
// FOUR THINGS HAVE TO HOLD.
//
//  1. ONCE. Each script is asked for at most once per document, and not at all when the page already carries
//     its tag: the Server host writes one after the runtime's own for everything a page it rendered asks for, so
//     on a first visit they run where they always ran, straight after the runtime.
//  2. THE SAME PLACE IN LINE. The hooks used to be imported between the runtime's shared listeners and the
//     host's own, and two contracts lean on that: a field a `data-rask-clear` button empties is announced
//     BEFORE the click reaches the page's handler, and a click a hook cancelled is not sent at all. A listener
//     added a round trip later would be last. So a place is kept, here, at import time, for the three events
//     where it matters, and a hook that arrives late takes it (`listen` in rask-owned.ts).
//  3. NOTHING LOST ON THE WAY. Between "an attribute was seen" and "its script ran" a reader can hover, press
//     or type. Those events are kept (a bounded few), for each script on its way, and handed to its hooks, and only
//     to them, when it arrives.
//  4. NEXT TO NOTHING AT IDLE. One MutationObserver, filtered to the attributes whose script the page does not have
//     yet: it hears less with every script that came, and stops when there is none left.

import {HOOKS, PLATFORM} from "./rask-hook-table.js";
import {busy, page, seam, taken} from "./rask-owned.js";

/** The mark on a hook script's own <script>, saying which it is, whoever wrote it: the Server host into the page, or `load` below. */
const TAG = "data-rask-hooks";

interface Script {
    name: string;
    /** The attributes that ask for it. */
    attributes: string[];
    selector: string;
}

/** The scripts the page has not asked for yet, in the order they run in; rask-hooks.js, which the others lean on, first. */
let waiting: Script[] = Object.keys(HOOKS).map(function (name) {
    const attributes = HOOKS[name].split(" ").filter(Boolean).map(function (attribute) { return "data-rask-" + attribute; });
    if (!name) attributes.push(...PLATFORM.split(" "));
    return {name, attributes, selector: attributes.map(asking).join(",")};
});

function asking(attribute: string): string {
    return attribute === "role" ? "input[role=switch],[role=tablist],[role=menu]" : "[" + attribute + "]";
}

// What a reader can do to a hooked element before its hook is there. Not the ones that fire per pixel
// (pointermove, scroll): a drag or a chart's cursor picks up at the next one.
const KEPT = [
    "pointerover", "pointerout", "pointerdown", "pointerup", "mousedown", "click", "focusin", "focusout",
    "keydown", "beforeinput", "input", "change", "paste", "beforetoggle", "toggle", "close",
];
const KEPT_AT_MOST = 64;

function keep(e: Event): void {
    for (const script in seam.missed) {
        const missed = seam.missed[script];
        if (missed.length < KEPT_AT_MOST) {
            missed.push(e);
        }
    }
}

function reserve(target: EventTarget, type: string): void {
    if (seam.reserved[type]) {
        return; // a second copy of the runtime in one document: the place is kept, and the hooks may be in it
    }
    const place: ((e: Event) => void)[] = seam.reserved[type] = [];
    target.addEventListener(type, function (e) {
        for (let i = 0; i < place.length; i++) {
            place[i](e);
        }
    });
}

// At IMPORT time, which is where the hooks' own listeners used to be added: after the shared modules', before
// the host's.
if (page) {
    reserve(page, "click");
    reserve(page, "change");
    reserve(window, "popstate");
}

function load(doc: Document, script: string, url: string, nonce: string | undefined): void {
    if (doc.querySelector("script[" + TAG + '="' + script + '"]')) {
        return; // the page came with it
    }
    (seam.missed ||= {})[script] = [];
    for (const type of KEPT) {
        doc.addEventListener(type, keep, true); // once, however many scripts are on their way
    }
    // Busy until the hooks have run (rask-busy.ts): a press made meanwhile is held for them, not yet answered.
    const release = busy();
    const done = function (): void {
        release();
        taken(script); // the script took them as it ran; after a failed load there is nobody to hand them to
        if (!seam.missed) {
            for (const type of KEPT) {
                doc.removeEventListener(type, keep, true);
            }
        }
    };
    const el = tag(doc, script, url, nonce);
    el.async = false; // the scripts run in the order they are added in: rask-hooks.js before what leans on it
    el.onload = done;
    el.onerror = done;
    doc.head.appendChild(el);
}

function tag(doc: Document, script: string, url: string, nonce: string | undefined): HTMLScriptElement {
    const el = doc.createElement("script");
    el.src = script ? url.replace(/\.js(?=\?|$)/, "/" + script + ".js") : url;
    el.setAttribute(TAG, script);
    // The morph owns <head>; this is how a node tells it "not yours" (rask-morph.ts).
    el.setAttribute("data-rask-managed", "");
    if (nonce) {
        el.nonce = nonce;
    }
    return el;
}

// The scripts of rask-hooks/alone/ that were asked for, each until it ran: whoever asks meanwhile, or later, waits for the
// same one, so what was asked first is still done first. One that could not be loaded is asked for again.
const alone: {[script: string]: Promise<void> | undefined} = {};

function fetchAlone(doc: Document, script: string, url: string, nonce: string | undefined): Promise<void> {
    return alone[script] = alone[script] || new Promise<void>(function (ran, failed) {
        const el = tag(doc, script, url, nonce);
        el.onload = function () { ran(); };
        el.onerror = function () {
            alone[script] = undefined;
            el.remove();
            failed(new Error("Rask: " + el.src + " could not be loaded"));
        };
        doc.head.appendChild(el);
    });
}

function asks(node: Node, selector: string): boolean {
    return !!selector && node instanceof Element && (node.matches(selector) || node.querySelector(selector) !== null);
}

/**
 * Loads each hook script when the page first carries an attribute that asks for it: now, if it already does, and
 * otherwise when a render, a navigation or a script adds one. `url` is rask-hooks.js's; the others stand in the folder
 * of its name beside it. `nonce` is the runtime's own script nonce, for a page whose policy admits scripts by nonce.
 */
export function loadHooksOnDemand(url: string, nonce?: string): void {
    if (!page) {
        return;
    }
    const doc = page;
    seam.alone = function (script) { return fetchAlone(doc, script, url, nonce); };
    if (doc.readyState === "loading") {
        // The Server host's runtime runs while the page is still being read, and the tags the server wrote for
        // the hooks come AFTER the runtime's own: they are not in the document yet. Looking now would miss them
        // and ask for the scripts a second time, so the look waits for the end of the page.
        doc.addEventListener("DOMContentLoaded", function () { loadHooksOnDemand(url, nonce); }, {once: true});
        return;
    }
    let watcher: MutationObserver | null = null;
    // Loads what `nodes` ask for, and watches from then on for what is left.
    const look = function (nodes: Node[], script?: string): void {
        const found = waiting.filter(function (s) { return s.name === script || nodes.some(function (node) { return asks(node, s.selector); }); });
        if (found.length) {
            // rask-hooks.js with whichever comes first: the others are built on it.
            if (waiting[0].name === "" && found[0] !== waiting[0]) found.unshift(waiting[0]);
            waiting = waiting.filter(function (s) { return found.indexOf(s) < 0; });
            for (const s of found) load(doc, s.name, url, nonce);
        }
        if (typeof MutationObserver !== "function" || (watcher && !found.length)) {
            return;
        }
        watcher ||= new MutationObserver(function (records) {
            const changed: Node[] = [];
            for (const record of records) {
                if (record.type === "attributes") changed.push(record.target); else changed.push(...record.addedNodes);
            }
            look(changed);
        });
        watcher.disconnect();
        if (waiting.length) {
            watcher.observe(doc.documentElement, {
                subtree: true, childList: true, attributes: true,
                attributeFilter: waiting.reduce<string[]>(function (all, s) { return all.concat(s.attributes); }, []),
            });
        }
    };
    seam.fetch = function (script) { look([], script); };
    look([doc.documentElement]);
}
