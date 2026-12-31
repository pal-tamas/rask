// Where focus is, and what it was opened from, for the day a render takes away the row that holds it: a deleted row,
// one another reader deleted. The browser then puts focus on <body>, and a keyboard reader starts again from the top
// of the page. Handing it on is rask-hooks/rows.ts's, a script fetched the first time a page loses such a row; every
// page pays for no more than this.
//
// A DIALOG OR A MENU IN BETWEEN. The confirm dialog holds focus as the row goes, and what opened it went with the row,
// so each layer remembers where focus came from.

import {seam, type Rows} from "./rask-owned.js";
import {patches} from "./rask-written.js";

const LAYER = "dialog,[popover],[data-rask-focus-trap]";
// Dialogs and menus opened one from another: no page goes this deep, and two that name each other end here.
const DEEPEST = 5;

if (typeof document !== "undefined" && typeof MutationObserver === "function") {
    const doc = document;
    const openers = new WeakMap<Element, Element>();
    const rows: Rows = seam.rows = {
        last: null,
        on: "",
        gone: [],
        places: function () {
            const found: Element[] = [];
            for (let at = rows.last; at && found.length < DEEPEST;) {
                found.push(at);
                const layer: Element | null = at.closest(LAYER);
                at = layer && openers.get(layer) || null;
            }
            return found;
        },
    };
    doc.addEventListener("focusin", function (e) {
        const el = e.target as Element;
        const layer = el.closest(LAYER);
        if (layer && rows.last && !layer.contains(rows.last)) openers.set(layer, rows.last);
        rows.last = el;
        rows.on = location.pathname;
    }, true);
    // A press on nothing lets go of it.
    doc.addEventListener("pointerdown", function (e) {
        if (rows.last && !rows.last.contains(e.target as Node)) rows.last = null;
    }, {capture: true, passive: true});
    let rendered = 0;
    const taken = new WeakSet<Element>();
    new MutationObserver(function (records) {
        const render = patches() !== rendered;
        rendered = patches();
        // One a render took is waited on, until the dialog over it has closed.
        const gone = rows.places().filter(function (place) { return !place.isConnected && !taken.has(place); });
        if (rows.on === location.pathname && !gone.length) return;
        if (!render || rows.on !== location.pathname) {
            // What a script of the page took away itself, a calendar's month say, or a page that was left: no row that went.
            rows.last = null;
        } else if (gone.some(function (place) { return place.closest("[data-rask-key]"); })) {
            gone.forEach(function (place) { taken.add(place); });
            rows.gone.push(...records);
            if (rows.heard) rows.heard(); else seam.fetch?.("rows");
        }
    }).observe(doc, {childList: true, subtree: true});
}
