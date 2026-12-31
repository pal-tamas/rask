// Panels side by side, or one under another, with a line between two that the reader moves (data-rask-resizable).
//
//   data-rask-resizable="horizontal | vertical"     the group: its panels and its handles are its own children
//   data-rask-panel="<least> <most>"                a panel, and how small and how large it may be, in hundredths of the group
//   data-rask-resize                                a handle, role="separator" between the panels beside it
//
// A panel's size is its `flex-grow`, as the page renders it: the panels share the group in that proportion, so what is drawn before
// this script is what it goes on from. A handle that is dragged takes from the panels on the one side and gives to the one on the
// other; a panel that can't get smaller passes it on to the next one. The arrows move a handle by five hundredths, Home and End as
// far as it goes. What the reader made of it is held against the page's renders (rask-owned.ts).

import {listen, near, own, page} from "../rask-owned.js";

const GROUP = "[data-rask-resizable]";
const PANEL = "data-rask-panel";
const HANDLE = "[data-rask-resize]";
const STEP = 5;

/** How large each panel is after `by` was moved over the handle after panel `at`: hundredths, each within its own bounds. */
export function moved(sizes: readonly number[], bounds: readonly (readonly [number, number])[], at: number, by: number): number[] {
    const next = sizes.slice();
    const grows = by > 0 ? at : at + 1;
    // The nearest first, on the side that gives.
    const gives = by > 0 ? sizes.map((_, i) => i).slice(at + 1) : sizes.map((_, i) => i).slice(0, at + 1).reverse();
    let left = Math.min(Math.abs(by), bounds[grows][1] - sizes[grows]);
    for (const i of gives) {
        const taken = Math.max(0, Math.min(left, next[i] - bounds[i][0]));
        next[i] -= taken;
        next[grows] += taken;
        left -= taken;
    }
    return next;
}

function panelsOf(group: Element): HTMLElement[] {
    return Array.prototype.filter.call(group.children, function (c: Element) { return c.hasAttribute(PANEL); });
}

function handlesOf(group: Element): HTMLElement[] {
    return Array.prototype.filter.call(group.children, function (c: Element) { return c.matches(HANDLE); });
}

function sizesOf(panels: HTMLElement[]): number[] {
    const grown = panels.map(function (p) { return parseFloat(getComputedStyle(p).flexGrow) || 0; });
    const all = grown.reduce(function (a, b) { return a + b; }, 0) || 1;
    return grown.map(function (g) { return g * 100 / all; });
}

function boundsOf(panels: HTMLElement[]): [number, number][] {
    return panels.map(function (p) {
        const [least, most] = (p.getAttribute(PANEL) || "").split(" ").map(Number);
        return [least || 0, most || 100];
    });
}

/** The panel before the handle, by its place among the group's. */
function placeOf(handle: Element, panels: HTMLElement[]): number {
    return panels.filter(function (p) { return !!(p.compareDocumentPosition(handle) & Node.DOCUMENT_POSITION_FOLLOWING); }).length - 1;
}

function say(el: Element, name: string, value: string): void {
    if (el.getAttribute(name) !== value) {
        own(el, name);
        el.setAttribute(name, value);
    }
}

function tell(group: Element): void {
    const panels = panelsOf(group);
    const [sizes, bounds] = [sizesOf(panels), boundsOf(panels)];
    handlesOf(group).forEach(function (handle) {
        const at = placeOf(handle, panels);
        if (at < 0 || at >= panels.length - 1) {
            return;
        }
        const [least, most] = [moved(sizes, bounds, at, -100)[at], moved(sizes, bounds, at, 100)[at]];
        say(handle, "aria-valuenow", String(Math.round(sizes[at])));
        say(handle, "aria-valuemin", String(Math.round(least)));
        say(handle, "aria-valuemax", String(Math.round(most)));
    });
}

function resize(group: Element, sizes: number[]): void {
    panelsOf(group).forEach(function (panel, i) {
        own(panel, "style");
        panel.style.flexGrow = String(sizes[i]);
    });
    tell(group);
}

if (page) {
    let held: {handle: HTMLElement; group: Element; at: number; from: number; sizes: number[]; bounds: [number, number][]} | null = null;

    const along = function (group: Element, e: PointerEvent): number {
        if (group.getAttribute("data-rask-resizable") === "vertical") {
            return e.clientY;
        }
        return getComputedStyle(group).direction === "rtl" ? -e.clientX : e.clientX;
    };
    const room = function (group: Element, panels: HTMLElement[]): number {
        const down = group.getAttribute("data-rask-resizable") === "vertical";
        return panels.reduce(function (all, p) { const box = p.getBoundingClientRect(); return all + (down ? box.height : box.width); }, 0) || 1;
    };

    listen("pointerdown", function (e) {
        const handle = near(e.target, HANDLE) as HTMLElement | null;
        const group = handle && handle.closest(GROUP);
        if (!handle || !group || e.button !== 0 || handle.getAttribute("aria-disabled") === "true") {
            return;
        }
        const panels = panelsOf(group);
        const at = placeOf(handle, panels);
        if (at < 0 || at >= panels.length - 1) {
            return;
        }
        e.preventDefault(); // no text is selected on the way
        held = {handle, group, at, from: along(group, e), sizes: sizesOf(panels), bounds: boundsOf(panels)};
        handle.focus({preventScroll: true});
        handle.setPointerCapture(e.pointerId);
        say(handle, "data-separator", "active");
    }, true);
    listen("pointermove", function (e) {
        if (held) {
            const by = (along(held.group, e) - held.from) * 100 / room(held.group, panelsOf(held.group));
            resize(held.group, moved(held.sizes, held.bounds, held.at, by));
        }
    }, true);
    const drop = function (): void {
        if (held) {
            say(held.handle, "data-separator", "inactive");
            held = null;
        }
    };
    listen("pointerup", drop, true);
    listen("pointercancel", drop, true);

    listen("keydown", function (e) {
        const handle = near(e.target, HANDLE) as HTMLElement | null;
        const group = handle && handle.closest(GROUP);
        if (!handle || !group || e.defaultPrevented || e.ctrlKey || e.metaKey || e.altKey || handle.getAttribute("aria-disabled") === "true") {
            return;
        }
        const down = group.getAttribute("data-rask-resizable") === "vertical";
        const turned = !down && getComputedStyle(group).direction === "rtl" ? -1 : 1;
        const by = e.key === (down ? "ArrowDown" : "ArrowRight") ? STEP * turned : e.key === (down ? "ArrowUp" : "ArrowLeft") ? -STEP * turned
            : e.key === "Home" ? -100 : e.key === "End" ? 100 : 0;
        const panels = panelsOf(group);
        const at = placeOf(handle, panels);
        if (by && at >= 0 && at < panels.length - 1) {
            e.preventDefault();
            resize(group, moved(sizesOf(panels), boundsOf(panels), at, by));
        }
    });

    // What a handle says of itself is worked out from what is drawn: at first, and whenever a group is.
    const all = function (): void { page!.querySelectorAll(GROUP).forEach(tell); };
    if (page.readyState === "loading") page.addEventListener("DOMContentLoaded", all); else all();
    if (typeof MutationObserver === "function") {
        new MutationObserver(function (records) {
            if (records.some(function (r) { return Array.prototype.some.call(r.addedNodes, function (n: Node) { return n instanceof Element && (n.matches(GROUP + "," + GROUP + " > *") || n.querySelector(GROUP) !== null); }); })) {
                all();
            }
        }).observe(page.documentElement, {subtree: true, childList: true});
    }
}
