// A disclosure: a button that shows and hides a part of the page, in the press and with no round trip.
//
// The box around the two says `data-rask-disclosure="<turn> open|closed"`; the button, anywhere in it, says
// `data-rask-discloses` and names the part in `aria-controls`. A press turns it: `aria-expanded` and `data-panel-open` on
// the button, `hidden` on the part, `data-open` or `data-closed` on the part and the box. All of it is held against the
// morph (rask-owned.ts), so a page drawn meanwhile leaves it as the reader has it.
//
// WHERE THE PAGE LISTENS the box holds one hidden field as its first child: "open" or "closed" is written into it and told
// with `input` and `change`, as a tab row's is. What it says is the state and not "it was pressed", so two quick presses
// and an answer that comes late cannot leave the page and the browser on different sides.
//
// THE PAGE'S WORD is the box's: a new turn is the page opening or closing it itself, the same turn is the answer to a
// press, which may be late and is not shown (pageSays, rask-tabs.ts).

import {listen, near, own, page} from "./rask-owned.js";
import {pageSays} from "./rask-tabs.js";

const BOX = "data-rask-disclosure";
const BUTTON = "[data-rask-discloses]";

const told = new WeakMap<Element, string[]>();

function hold(el: Element, name: string, on: boolean, value = ""): void {
    own(el, name);
    if (on) el.setAttribute(name, value); else el.removeAttribute(name);
}

function mark(el: Element, open: boolean): void {
    hold(el, "data-open", open);
    hold(el, "data-closed", !open);
}

function draw(box: Element, open: boolean): void {
    mark(box, open);
    for (const button of box.querySelectorAll(BUTTON)) {
        // One inside a disclosure inside this one is that one's.
        if (button.closest("[" + BOX + "]") !== box) continue;
        hold(button, "aria-expanded", true, open ? "true" : "false");
        hold(button, "data-panel-open", open);
        const part = page!.getElementById(button.getAttribute("aria-controls") || "");
        if (part) {
            mark(part, open);
            hold(part, "hidden", !open);
        }
    }
}

if (page) {
    listen("click", function (e) {
        const button = near(e.target, BUTTON);
        const box = button && button.closest("[" + BOX + "]");
        if (!button || !box) return;
        const open = button.getAttribute("aria-expanded") !== "true";
        draw(box, open);
        const field = box.firstElementChild;
        if (field instanceof HTMLInputElement && field.type === "hidden") {
            field.value = open ? "open" : "closed";
            const waits = told.get(box);
            if (waits) waits.push(field.value); else told.set(box, [field.value]);
            field.dispatchEvent(new Event("input", {bubbles: true}));
            field.dispatchEvent(new Event("change", {bubbles: true}));
        }
    });

    if (typeof MutationObserver === "function") {
        new MutationObserver(function (records) {
            for (const record of records) {
                const box = record.target as Element;
                const said = pageSays(record.oldValue, box.getAttribute(BOX), told.get(box) || []);
                if (said !== null) {
                    draw(box, said === "open");
                }
            }
        }).observe(page.documentElement, {subtree: true, attributes: true, attributeOldValue: true, attributeFilter: [BOX]});
    }
}
