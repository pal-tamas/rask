// Slides in a row, or one under another, that the reader moves through (data-rask-slides): what shadcn's carousel has from Embla.
//
//   data-rask-slides="horizontal | vertical"        the root
//   data-rask-slides-align="start | center | end"   where a slide comes to rest in the view
//   data-rask-slides-loop                           past the last comes the first
//   data-rask-slides-autoplay="<ms>"                it goes on by itself
//   data-rask-slides-view                           what is looked through; its one child holds the slides
//   data-rask-slides-go="previous | next"           a button
//   data-rask-slides-said                           a hidden field that is told "<which> <of how many>", at first and with every change
//
// The rules are Embla's (MIT, github.com/davidjerleke/embla-carousel). A place to rest is where a slide stands as `align` says, but never past
// either end, and places that are the same are one: five slides three at a time have three. The buttons go from one place to the next and are
// disabled where there is none, and so do the arrow keys anywhere inside. A mouse drags the row; a fast pull goes to the next place, a slow one to
// the nearest. The view is a box the browser scrolls (parts.css), so a finger moves it with the browser's own feel.
//
// By itself it goes on until a slide is pressed or focused, waits while the pointer is over it, and never starts for who asked for less motion.

import {listen, near, own, page} from "../rask-owned.js";

const ROOT = "[data-rask-slides]";
const VIEW = "[data-rask-slides-view]";

/** One slide along the row: where it begins, from the row's own beginning, and how long it is. */
export interface Slide { start: number; size: number; }

/** Where the row can rest: each slide as `align` says, none past an end, each place once. */
export function places(slides: readonly Slide[], view: number, align: string): number[] {
    const last = slides[slides.length - 1];
    const most = last ? Math.max(0, last.start + last.size - view) : 0;
    const all = slides.map(function (s) {
        const spare = align === "start" ? 0 : align === "end" ? view - s.size : (view - s.size) / 2;
        return Math.round(Math.max(0, Math.min(most, s.start - spare)));
    });
    return all.length ? all.filter(function (at, i) { return i === 0 || at !== all[i - 1]; }) : [0];
}

export function nearest(stops: readonly number[], at: number): number {
    let best = 0;
    stops.forEach(function (stop, i) { if (Math.abs(stop - at) < Math.abs(stops[best] - at)) best = i; });
    return best;
}

/** Which place a row let go at `at` with `speed` (pixels a millisecond, forward is more) goes to. */
export function released(stops: readonly number[], from: number, at: number, speed: number, view: number): number {
    const force = speed * 300;
    const enough = Math.max(50, Math.min(225, view * 0.2));
    return Math.abs(force) < enough ? nearest(stops, at + force) : Math.max(0, Math.min(stops.length - 1, from + (force > 0 ? 1 : -1)));
}

interface Row { index: number; count: number; going: boolean; timer: number; ended: boolean; }

const rows = new WeakMap<Element, Row>();

function viewOf(root: Element): HTMLElement | null {
    const view = root.querySelector<HTMLElement>(VIEW);
    return view && view.closest(ROOT) === root && view.firstElementChild ? view : null;
}

function isDown(root: Element): boolean { return root.getAttribute("data-rask-slides") === "vertical"; }

function isTurned(root: Element, view: Element): boolean { return !isDown(root) && getComputedStyle(view).direction === "rtl"; }

function scrolled(root: Element, view: HTMLElement): number { return isDown(root) ? view.scrollTop : Math.abs(view.scrollLeft); }

/** The places of the row as it is laid out now; how far its slides begin before the view does is told to the browser's own snapping. */
function stopsOf(root: Element, view: HTMLElement): number[] {
    const [down, turned] = [isDown(root), isTurned(root, view)];
    const inner = view.firstElementChild!.getBoundingClientRect();
    const box = view.getBoundingClientRect();
    const slides = Array.prototype.map.call(view.firstElementChild!.children, function (slide: Element) {
        const its = slide.getBoundingClientRect();
        return {start: down ? its.top - inner.top : turned ? inner.right - its.right : its.left - inner.left, size: down ? its.height : its.width};
    }) as Slide[];
    const lead = (down ? inner.top - box.top : turned ? box.right - inner.right : inner.left - box.left) + scrolled(root, view);
    const said = Math.round(lead) + "px";
    if (view.style.getPropertyValue("--rask-slides-lead") !== said) {
        own(view, "style");
        view.style.setProperty("--rask-slides-lead", said);
    }
    return places(slides, down ? inner.height : inner.width, root.getAttribute("data-rask-slides-align") || "center");
}

function tell(root: Element, row: Row, stops: number[], index: number): void {
    const loops = root.hasAttribute("data-rask-slides-loop");
    root.querySelectorAll<HTMLElement>("[data-rask-slides-go]").forEach(function (button) {
        if (button.closest(ROOT) !== root) return;
        const off = !loops && (button.getAttribute("data-rask-slides-go") === "next" ? index >= stops.length - 1 : index <= 0);
        own(button, "disabled");
        if (off !== button.hasAttribute("disabled")) button.toggleAttribute("disabled", off);
    });
    if (row.index === index && row.count === stops.length) return;
    row.index = index;
    row.count = stops.length;
    const field = root.querySelector<HTMLInputElement>(":scope > input[data-rask-slides-said]");
    if (field) {
        field.value = index + " " + stops.length;
        field.dispatchEvent(new Event("change", {bubbles: true}));
    }
}

function rowOf(root: Element): Row {
    let row = rows.get(root);
    if (!row) rows.set(root, row = {index: -1, count: 0, going: false, timer: 0, ended: false});
    return row;
}

function calm(): boolean { return typeof matchMedia === "function" && matchMedia("(prefers-reduced-motion: reduce)").matches; }

function go(root: Element, view: HTMLElement, stops: number[], index: number): void {
    const row = rowOf(root);
    row.going = Math.abs(scrolled(root, view) - stops[index]) > 1;
    const at = stops[index] * (isTurned(root, view) ? -1 : 1);
    view.scrollTo({[isDown(root) ? "top" : "left"]: at, behavior: calm() ? "instant" : "smooth"});
    tell(root, row, stops, index);
}

function step(root: Element, by: number): void {
    const view = viewOf(root);
    if (!view) return;
    const stops = stopsOf(root, view);
    const index = Math.max(0, rowOf(root).index) + by;
    if (root.hasAttribute("data-rask-slides-loop")) go(root, view, stops, (index + stops.length) % stops.length);
    else if (index >= 0 && index < stops.length) go(root, view, stops, index);
}

function sync(root: Element): void {
    const view = viewOf(root);
    if (!view || view.hasAttribute("data-dragging")) return; // which slide it is, is settled where the mouse lets go
    const [row, stops] = [rowOf(root), stopsOf(root, view)];
    const at = scrolled(root, view);
    if (row.going && Math.abs(at - stops[Math.min(row.index, stops.length - 1)]) > 1) return; // on its way where a button sent it
    row.going = false;
    tell(root, row, stops, nearest(stops, at));
}

// ----- By itself ---------------------------------------------------------------------------------------------------

function wait(root: Element): void {
    window.clearTimeout(rowOf(root).timer);
    rowOf(root).timer = 0;
}

function play(root: Element): void {
    const row = rowOf(root);
    const ms = Number(root.getAttribute("data-rask-slides-autoplay"));
    wait(root);
    if (!(ms > 0) || row.ended || calm()) return;
    row.timer = window.setTimeout(function () {
        const view = root.isConnected ? viewOf(root) : null;
        if (!view) return;
        const stops = stopsOf(root, view);
        go(root, view, stops, row.index + 1 < stops.length ? row.index + 1 : 0);
        play(root);
    }, ms);
}

function end(root: Element): void {
    rowOf(root).ended = true;
    wait(root);
}

if (page) {
    const doc = page;
    let held: {root: Element; view: HTMLElement; from: number; at: number; x: number; speed: number; time: number; moved: boolean} | null = null;

    const along = function (root: Element, e: PointerEvent): number { return isDown(root) ? e.clientY : isTurned(root, viewOf(root)!) ? -e.clientX : e.clientX; };
    const place = function (root: Element, view: HTMLElement, at: number): void {
        if (isDown(root)) view.scrollTop = at; else view.scrollLeft = isTurned(root, view) ? -at : at;
    };

    listen("click", function (e) {
        const button = near(e.target, "[data-rask-slides-go]");
        const root = button && button.closest(ROOT);
        if (root && !button!.hasAttribute("disabled")) step(root, button!.getAttribute("data-rask-slides-go") === "next" ? 1 : -1);
    });
    listen("keydown", function (e) {
        const root = e.key === "ArrowLeft" || e.key === "ArrowRight" ? near(e.target, ROOT) : null;
        if (root) {
            e.preventDefault();
            step(root, e.key === "ArrowRight" ? 1 : -1);
        }
    }, true);

    listen("pointerdown", function (e) {
        const view = near(e.target, VIEW) as HTMLElement | null;
        const root = view && view.closest(ROOT);
        if (!view || !root) return;
        end(root);
        rowOf(root).going = false;
        if (e.pointerType === "mouse" && e.button === 0 && !near(e.target, "input, select, textarea, [contenteditable]")) {
            const x = along(root, e);
            held = {root, view, from: x, at: scrolled(root, view), x, speed: 0, time: e.timeStamp, moved: false};
        }
    }, true);
    listen("pointermove", function (e) {
        if (!held) return;
        const x = along(held.root, e);
        if (!held.moved) {
            if (Math.abs(x - held.from) < 10) return;
            held.moved = true;
            own(held.view, "data-dragging");
            held.view.setAttribute("data-dragging", ""); // no snapping on the way (parts.css)
        }
        e.preventDefault();
        place(held.root, held.view, held.at - (x - held.from));
        const passed = e.timeStamp - held.time;
        if (passed > 0) held.speed = (held.x - x) / passed;
        held.x = x;
        held.time = e.timeStamp;
    }, true);
    const drop = function (e: PointerEvent): void {
        const was = held;
        held = null;
        if (!was || !was.moved) return;
        was.view.removeAttribute("data-dragging");
        const stops = stopsOf(was.root, was.view);
        const speed = e.timeStamp - was.time > 170 ? 0 : was.speed; // it stood still before it was let go
        go(was.root, was.view, stops, released(stops, rowOf(was.root).index, scrolled(was.root, was.view), speed, was.view.getBoundingClientRect()[isDown(was.root) ? "height" : "width"]));
        // A link the pull began on is not followed.
        const not = function (click: Event): void { click.preventDefault(); click.stopPropagation(); };
        window.addEventListener("click", not, {capture: true, once: true});
        window.setTimeout(function () { window.removeEventListener("click", not, true); }, 0);
    };
    listen("pointerup", drop, true);
    listen("pointercancel", drop, true);
    listen("dragstart", function (e) { if (near(e.target, VIEW)) e.preventDefault(); }, true); // a picture or a link is not what is dragged

    const pending = new Set<Element>();
    listen("scroll", function (e) {
        const root = e.target instanceof Element && e.target.matches(VIEW) ? e.target.closest(ROOT) : null;
        if (!root || pending.has(root)) return;
        pending.add(root);
        requestAnimationFrame(function () { pending.delete(root); sync(root); });
    }, {capture: true, passive: true});
    listen("scrollend", function (e) {
        const root = e.target instanceof Element && e.target.matches(VIEW) ? e.target.closest(ROOT) : null;
        if (root) sync(root); // the end of a way a later press has left already is not where the row rests
    }, true);
    listen("wheel", function (e) {
        const view = near(e.target, VIEW);
        const root = view && view.closest(ROOT);
        if (root) rowOf(root).going = false; // the reader takes it elsewhere
    }, {capture: true, passive: true});

    listen("mouseover", function (e) {
        const root = near(e.target, ROOT + "[data-rask-slides-autoplay]");
        if (root) wait(root);
    }, {capture: true, passive: true});
    listen("mouseout", function (e) {
        const root = near(e.target, ROOT + "[data-rask-slides-autoplay]");
        if (root && !(e.relatedTarget instanceof Node && root.contains(e.relatedTarget))) play(root);
    }, {capture: true, passive: true});
    listen("focusin", function (e) {
        const view = near(e.target, VIEW);
        const root = view && view.closest(ROOT);
        if (root) end(root);
    }, {capture: true, passive: true});

    // Laid out anew: what is chosen stays, where it stands now.
    const again = typeof ResizeObserver === "function" ? new ResizeObserver(function (entries) {
        entries.forEach(function (entry) {
            const root = entry.target.closest(ROOT);
            const view = root && viewOf(root);
            if (!root || !view || held) return;
            const [row, stops] = [rowOf(root), stopsOf(root, view)];
            if (row.index > 0) place(root, view, stops[Math.min(row.index, stops.length - 1)]);
            tell(root, row, stops, Math.min(Math.max(0, row.index), stops.length - 1));
        });
    }) : null;
    const adopt = function (root: Element): void {
        const view = viewOf(root);
        if (!view) return;
        sync(root);
        if (again) { again.observe(view); again.observe(view.firstElementChild!); }
        if (!rowOf(root).timer && !root.matches(":hover")) play(root);
    };
    const all = function (): void { doc.querySelectorAll(ROOT).forEach(adopt); };
    if (doc.readyState === "loading") doc.addEventListener("DOMContentLoaded", all); else all();
    if (typeof MutationObserver === "function") {
        new MutationObserver(function (records) {
            const changed = new Set<Element>();
            records.forEach(function (record) {
                const inside = record.target instanceof Element && record.target.parentElement?.matches(VIEW) ? record.target.closest(ROOT) : null;
                if (inside) changed.add(inside); // a slide came or went
                record.addedNodes.forEach(function (node) {
                    if (!(node instanceof Element)) return;
                    if (node.matches(ROOT)) changed.add(node);
                    node.querySelectorAll(ROOT).forEach(function (root) { changed.add(root); });
                });
            });
            changed.forEach(adopt);
        }).observe(doc.documentElement, {subtree: true, childList: true});
    }
}
