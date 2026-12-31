// A panel kept inside the viewport (data-rask-place).
//
// A popover that opens against a trigger — a menu, a popover, a list of options, a calendar — says where it
// wants to be: data-rask-place="<side> <align> <gap> <offset>" ("bottom start 5 0"), beside the CSS anchor
// rules that put it there with no script. Those rules can turn it to the other side and nothing else, so a
// panel near an edge hung off the viewport. This is what Flux UI does instead, measured on its live pages with
// the trigger held at every edge of a phone and of a desktop:
//
//   1. FLIP. The side asked for, then the same side aligned the other way, then the opposite side, then that
//      aligned the other way: the first that fits the viewport 5 px inside its edges is taken (Flux 2.22: a panel
//      that would end 3 px from the edge is turned, where 2.21 turned only one that passed it). When none does:
//      the one whose side fits and overflows least along it, and failing that the one that overflows least in
//      all (the roomier side).
//   2. SHIFT. Along the trigger's edge the panel is slid back to stay 5 px inside the viewport; one wider than
//      the viewport keeps its start edge at 5.
//   3. SIZE. A panel taller than what is left, 5 px from the edge, is given that as its max-height and scrolls
//      inside. Then it is placed again, with the height it now has. A panel that scrolls ITSELF and, held
//      to that height, overflows by less than two pixels is let go again: Flux leaves such a one be, and a
//      column of flex items takes up to fifteen pixels that way (measured on its first popover, which hangs
//      past the 5 px, and past the edge, by that much). One whose list scrolls inside it keeps the height.
//
// THE SIZE it is placed at is the one it has where it STANDS, not the one it has where nothing squeezes it: where it
// last landed — Flux's script leaves a panel's inset on it when it closes, and measures it there the next time it
// opens, whatever has moved since — and, the first time, where it HANGS at the side and alignment it asks for. A
// panel by the right edge is laid out in the room left there, narrowed to its min-width, and flipped and slid at
// that width (measured on fluxui.dev's popover, 2.22: opened first beside a trigger at the right edge it lands 192 px
// wide; opened 135 px further in it lands 288 px wide, turned to its trigger's end — unless it was last open by the
// edge, when it is measured 192 px wide there, fits unturned, and grows to the 276 px the room leaves it). Where it
// lands it is measured again and placed again until it keeps its width.
//
// THE ANCHOR is the one the panel already names: the last element whose style says `anchor-name` with the
// panel's `position-anchor`. A panel whose style names none is placed against what shows it: the element whose
// data-rask-tooltip or data-rask-toggle names its id — the first one in it, when the panel stands in it too — or its
// `popovertarget` button. And
// one nothing names sits at the pointer (--rask-context-x / -y, which the context-menu opener sets) — flipped,
// slid and held to a height as any other (Flux 2.22 holds its context menu too).
//
// OVER ITS TRIGGER. A list that says `over` as its fifth word opens with its chosen row, or its first, where the trigger
// is, and the row's words where the trigger's stand, as a select of the system's does (Base UI's
// alignItemWithTrigger), and says it has no side. Where the row is, is read as it opens and kept while it is open. With no room for the whole
// list there, and under a finger, it opens at its side as any other.
//
// THE SIDE IT TOOK. A panel that says `data-side` (and `data-align`) is told the ones it landed on, and so is what it
// draws of itself, a tooltip's point: a class that slides it in or draws the point reads them.
//
// WHAT IT WRITES is one rule per open panel in a stylesheet of its own, keyed on data-rask-placed, which it
// holds against the morph: the panel's style attribute stays the render's, a strict Content-Security-Policy
// has nothing to object to, and a closed panel is the stylesheet's and the anchor rules' again. The panel is
// `position: absolute` at page coordinates while placed, so it scrolls with the page untouched, as Flux's does.
//
// STANDING DOWN. A panel whose `--rask-place` computes to `none` is the stylesheet's alone: nothing is written
// for it, for as long as that holds. It is how a panel that hangs from its trigger on a desktop is something
// else on a phone — Flux UI's date picker is a sheet centred over the page under 640 px — with the breakpoint
// stated once, in the stylesheet: `max-sm:[--rask-place:none]`. Asked again on every pass, so a window dragged
// across the breakpoint with the panel open changes hands as it goes.
//
// CLOSING. A panel whose stylesheet keeps it drawn while it fades (`transition: display allow-discrete`) stays where it
// was until that is over. Put back to the anchor rules at once, one slid in from an edge would jump as it goes.
//
// WHEN: in the task that opens it and again before the next frame is drawn — a panel is never painted where
// the anchor rules alone would have left it — then whenever something scrolls, the window is resized or the
// panel or its anchor changes size, once per frame: every open panel is measured in one pass and written in
// one. Nothing is sent to the page.

import {disown, isShown, listen, own, page} from "./rask-owned.js";

const PLACE = "data-rask-place";
const PLACED = "data-rask-placed";
/** How far a panel stays from the viewport's edge. */
const EDGE = 5;

/** A box in viewport coordinates. */
export interface Box {
    x: number;
    y: number;
    w: number;
    h: number;
}

/** Where a panel lands in the viewport, the side and alignment it took, and the height it is held to — null when it fits. */
export interface Landing {
    x: number;
    y: number;
    side: string;
    align: string;
    cap: number | null;
}

const OTHER: {[name: string]: string} = {
    top: "bottom", bottom: "top", left: "right", right: "left", start: "end", end: "start", center: "center",
};

function upright(side: string): boolean {
    return side === "top" || side === "bottom";
}

// The panel's corner for one side and alignment, before anything keeps it in view.
function corner(side: string, align: string, a: Box, w: number, h: number, gap: number, offset: number, rtl: boolean): number[] {
    const up = upright(side);
    const from = up ? a.x : a.y;
    const span = up ? a.w : a.h;
    const size = up ? w : h;
    const mirrored = up && rtl;
    const along = align === "center"
        ? from + (span - size) / 2 + (mirrored ? -offset : offset)
        : (align === "end") !== mirrored ? from + span - size - offset : from + offset;
    const across = side === "bottom" ? a.y + a.h + gap
        : side === "top" ? a.y - gap - h
            : side === "right" ? a.x + a.w + gap : a.x - gap - w;
    return up ? [along, across] : [across, along];
}

// How far a box reaches past each edge of the viewport less the 5 px a panel keeps from it; negative is room
// to spare.
function past(x: number, y: number, w: number, h: number, vw: number, vh: number): {[side: string]: number} {
    return {top: EDGE - y, bottom: y + h - (vh - EDGE), left: EDGE - x, right: x + w - (vw - EDGE)};
}

// Step 1: which side and alignment the panel takes.
function fit(side: string, align: string, a: Box, w: number, h: number, gap: number, offset: number,
    vw: number, vh: number, rtl: boolean): string[] {
    const tries = align === "center"
        ? [[side, align], [OTHER[side], align]]
        : [[side, align], [side, OTHER[align]], [OTHER[side], align], [OTHER[side], OTHER[align]]];
    let sided: string[] | null = null;
    let sidedBy = Infinity;
    let least = tries[0];
    let leastBy = Infinity;
    for (const t of tries) {
        const at = corner(t[0], t[1], a, w, h, gap, offset, rtl);
        const over = past(at[0], at[1], w, h, vw, vh);
        const up = upright(t[0]);
        // The edge the alignment pushes the panel towards comes first; a trigger longer than the panel turns it.
        let first = up ? ((t[1] === "start") !== rtl ? "right" : "left") : (t[1] === "start" ? "bottom" : "top");
        if ((up ? a.w > w : a.h > h)) {
            first = OTHER[first];
        }
        const main = over[t[0]];
        const one = over[first];
        const two = over[OTHER[first]];
        if (main <= 0 && one <= 0 && two <= 0) {
            return t;
        }
        if (main <= 0 && one < sidedBy) {
            sided = t;
            sidedBy = one;
        }
        const all = Math.max(main, 0) + Math.max(one, 0) + Math.max(two, 0);
        if (all < leastBy) {
            least = t;
            leastBy = all;
        }
    }
    return sided || least;
}

/**
 * Where a panel of `w` by `natural` lands against `a` in a viewport of `vw` by `vh`. `place` is the
 * attribute's value. `free` is a panel whose height is not to be held, whatever room there is.
 */
export function landing(place: string, a: Box, w: number, natural: number,
    vw: number, vh: number, rtl: boolean, free?: boolean): Landing {
    const words = place.split(" ");
    const gap = parseFloat(words[2]) || 0;
    const offset = parseFloat(words[3]) || 0;
    let h = natural;
    let x = 0;
    let y = 0;
    let cap: number | null = null;
    let took = words;
    // Capped, the panel is another height and may fit somewhere it did not: placed again, until it settles.
    for (let pass = 0; pass < 4; pass++) {
        const taken = took = fit(words[0], words[1] || "start", a, w, h, gap, offset, vw, vh, rtl);
        const at = corner(taken[0], taken[1], a, w, h, gap, offset, rtl);
        x = at[0];
        y = at[1];
        let room = vh - 2 * EDGE;
        if (upright(taken[0])) {
            x = Math.max(EDGE, Math.min(x, vw - EDGE - w));
            room = Math.min(room, taken[0] === "bottom" ? vh - EDGE - y : y + h - EDGE);
        } else {
            y = Math.max(EDGE, Math.min(y, vh - EDGE - h));
        }
        cap = !free && natural >= room ? room : null;
        const next = cap === null ? natural : Math.min(natural, cap);
        if (next === h) {
            break;
        }
        h = next;
    }
    return {x, y, side: took[0], align: took[1] || "start", cap};
}

/** One open panel while a pass places it. */
interface Placing {
    panel: HTMLElement;
    n: number;
    place: string;
    /** It has an anchor: not one opened at the pointer. */
    anchored: boolean;
    /** What it is placed against; null for a panel left where the stylesheet has it. */
    a: Box | null;
    rtl: boolean;
    /** Its size where nothing squeezes it, and the size it is being placed at. */
    natural: {w: number; h: number};
    size: {w: number; h: number};
    /** The height the last landing held it to. */
    cap: number | null;
    /** What its padding and border add to a `max-height` under `box-sizing: content-box`; 0 under `border-box`. */
    frame: number;
    /** Where its corner is when it opens over its trigger; null for one that opens at a side. */
    over: {x: number; y: number} | null;
    /** The inset its last landing wrote, in page coordinates, and the side and alignment it took. */
    inset?: string;
    side?: string;
    align?: string;
}

// What a panel's padding and border add above and below the height its `max-height` holds. A page with no reset —
// the kit's own sheet carries none — leaves a panel `content-box`, and a cap written as the room left would run the
// panel's padding and border past the viewport's edge.
/** What padding and border, in computed values top and bottom, add to a `max-height` under `boxSizing`. */
export function framed(boxSizing: string, sides: readonly string[]): number {
    return boxSizing === "border-box" ? 0
        : sides.reduce(function (sum, side) { return sum + (parseFloat(side) || 0); }, 0);
}

function frameOf(panel: Element): number {
    const style = getComputedStyle(panel);
    return framed(style.boxSizing, [style.paddingTop, style.paddingBottom, style.borderTopWidth, style.borderBottomWidth]);
}

// A panel's size as it is laid out. One that grows into view (a zoom from 95 %) is drawn smaller than it is for as long
// as that runs, and placed by what is drawn it would come to rest beside the middle. The drawn size is the finer one, so
// it is taken wherever the two say the same.
function sizeOf(panel: HTMLElement): {w: number; h: number} {
    const box = panel.getBoundingClientRect();
    const drawn = Math.abs(box.width - panel.offsetWidth) < 1 && Math.abs(box.height - panel.offsetHeight) < 1;
    return drawn ? {w: box.width, h: box.height} : {w: panel.offsetWidth, h: panel.offsetHeight};
}

// Which side of its anchor the panel is on, said where a render said the one asked for (data-side, data-align): on the
// panel and on a point it draws of itself. Held against the morph while it is open.
function said(p: Placing): void {
    for (const el of [p.panel, ...Array.from(p.panel.children)]) {
        for (const [name, value] of [["data-side", p.side], ["data-align", p.align]]) {
            if (value && el.hasAttribute(name!) && el.getAttribute(name!) !== value) {
                own(el, name!);
                el.setAttribute(name!, value);
            }
        }
    }
}

// The inset that hangs a panel at the side and alignment it asks for, in page coordinates.
function hangs(p: Placing, sx: number, sy: number): string {
    const words = p.place.split(" ");
    const at = corner(words[0], words[1] || "start", p.a!, p.natural.w, p.natural.h,
        parseFloat(words[2]) || 0, parseFloat(words[3]) || 0, p.rtl);
    return (at[1] + sy) + "px auto auto " + (at[0] + sx) + "px";
}

// Whether a panel placed at `size` came out another width, taking the size it is to be placed at next. A height
// measured under a cap is the cap's, so a capped panel keeps the height it was placed with.
function resized(p: Placing): boolean {
    const box = sizeOf(p.panel);
    if (Math.abs(box.w - p.size.w) < 0.5) {
        return false;
    }
    p.size = {w: box.w, h: p.cap === null ? box.h : p.size.h};
    return true;
}

if (page) {
    const doc = page;
    const view = window;
    /** The open panels: the number each one's rule is keyed on, and what it is placed against. */
    const open = new Map<HTMLElement, {n: number; anchor: Element | null; row?: {x: number; y: number}}>();
    /** Where each panel last landed, kept when it closes: it is measured there when it opens again. */
    const landed = new WeakMap<HTMLElement, string>();
    /** The rule the last pass left each open panel with. */
    const rests = new WeakMap<HTMLElement, string>();
    const HELD = "position:absolute!important;margin:0!important;translate:none!important;justify-self:auto!important;"
        + "align-self:auto!important;position-area:none!important;position-try-fallbacks:none!important;inset:";
    /** The panels on their way out, drawn for as long as their stylesheet fades them, with the rule that holds each where it was. */
    const leaving = new Map<HTMLElement, string>();
    let sheet: CSSStyleSheet | null = null;
    let written = "";
    let count = 0;
    let queued = false;

    const sizes = typeof ResizeObserver === "function" ? new ResizeObserver(function () { queue(); }) : null;

    function write(rules: string): void {
        leaving.forEach(function (held) { rules += held; });
        if (rules === written) {
            return;
        }
        if (!sheet) {
            sheet = new CSSStyleSheet();
            (doc as Document & { adoptedStyleSheets: CSSStyleSheet[] }).adoptedStyleSheets = doc.adoptedStyleSheets.concat(sheet);
        }
        sheet.replaceSync(written = rules);
    }

    function rule(n: number, inset: string, cap: number | null): string {
        return "[" + PLACED + '="' + n + '"]{' + HELD + inset + "!important"
            + (cap === null ? "" : ";max-height:" + cap + "px!important") + "}";
    }

    // The anchor the panel names, or null for the pointer.
    function anchorOf(panel: Element): Element | null {
        const named = /position-anchor:\s*(--[\w-]+)/.exec(panel.getAttribute("style") || "");
        if (!named) {
            const id = panel.id && '="' + panel.id + '"]';
            const shows = id ? doc.querySelector("[data-rask-tooltip" + id + ",[data-rask-toggle" + id) : null;
            // An element around the trigger and the panel, or the trigger itself.
            return shows ? shows.contains(panel) && shows.firstElementChild || shows : id ? doc.querySelector("[popovertarget" + id) : null;
        }
        const says = new RegExp("anchor-name:[^;]*" + named[1] + "(?![\\w-])");
        const anchors = doc.querySelectorAll('[style*="anchor-name"]');
        for (let i = anchors.length - 1; i >= 0; i--) {
            if (says.test(anchors[i].getAttribute("style")!)) {
                return anchors[i];
            }
        }
        return panel; // it names one that is not there: left where the stylesheet has it
    }

    // Where the right-click that opens a menu was: the two properties the opener (rask-dom.ts, in the runtime
    // every page loads) writes before it shows the menu — the point the reader pressed, or under what has focus
    // for the ContextMenu key and Shift+F10. Only one menu is open at a time, so one point serves.
    function pointer(): Box | null {
        const root = getComputedStyle(doc.documentElement);
        const x = parseFloat(root.getPropertyValue("--rask-context-x"));
        const y = parseFloat(root.getPropertyValue("--rask-context-y"));
        return isNaN(x) || isNaN(y) ? null : {x, y, w: 0, h: 0};
    }

    function release(panel: HTMLElement): void {
        panel.removeAttribute(PLACED);
        disown(panel, PLACED);
    }

    function forget(panel: HTMLElement): void {
        const held = open.get(panel);
        open.delete(panel);
        opening.delete(panel);
        const rested = rests.get(panel);
        if (held && rested && panel.isConnected && getComputedStyle(panel).display !== "none") {
            leaving.set(panel, rested);
            Promise.allSettled(panel.getAnimations().map(function (a) { return a.finished; })).then(function () {
                if (leaving.delete(panel) && !open.has(panel)) {
                    release(panel);
                }
            });
        } else {
            release(panel);
        }
        // The side stays as it is until the next render or the next open says another: it may be closing towards it.
        for (const el of [panel, ...Array.from(panel.children)]) {
            disown(el, "data-side");
            disown(el, "data-align");
        }
        if (sizes) {
            sizes.unobserve(panel);
            if (held && held.anchor) {
                sizes.unobserve(held.anchor);
            }
        }
    }

    // Where the corner of a list that opens over its trigger is, `size` being the list's where nothing squeezes it.
    function over(panel: HTMLElement, held: {anchor: Element | null; row?: {x: number; y: number}}, size: {w: number; h: number}, vw: number, vh: number): {x: number; y: number} | null {
        const anchor = held.anchor;
        if (!anchor || anchor === panel || (panel.getAttribute(PLACE) || "").split(" ")[4] !== "over" || view.matchMedia("(pointer: coarse)").matches) {
            return null;
        }
        const says = (anchor.firstElementChild || anchor).getBoundingClientRect();
        const rtl = getComputedStyle(panel).direction === "rtl";
        if (!held.row) {
            const row = panel.querySelector("[role=option][data-rask-list-coming=on]") || panel.querySelector("[role=option][aria-selected=true]") || panel.querySelector("[role=option]");
            if (!row) {
                return null;
            }
            const at = row.getBoundingClientRect();
            const words = (row.firstElementChild || row).getBoundingClientRect();
            const box = panel.getBoundingClientRect();
            const scale = box.height / size.h || 1; // drawn smaller for as long as it grows into view
            held.row = {x: ((rtl ? words.right : words.left) - box.left) / scale, y: (at.top + at.height / 2 - box.top) / scale};
        }
        const at = anchor.getBoundingClientRect();
        const x = Math.max(EDGE, Math.min((rtl ? says.right : says.left) - held.row.x, vw - EDGE - size.w));
        const y = at.top + at.height / 2 - held.row.y;
        return y >= EDGE && y + size.h <= vh - EDGE ? {x, y} : null;
    }

    // What a pass reads of the page — the viewport, the page's scroll, and each panel's anchor, box and content
    // size: when none of it has changed since the last pass left it, run() has nothing to do.
    function state(panels: HTMLElement[]): string {
        let said = doc.documentElement.clientWidth + " " + doc.documentElement.clientHeight + " " + view.scrollX + " " + view.scrollY;
        for (const panel of panels) {
            const held = open.get(panel)!;
            const at = held.anchor ? held.anchor.getBoundingClientRect() : null;
            const a = at ? {x: at.left, y: at.top, w: at.width, h: at.height} : pointer();
            const box = panel.getBoundingClientRect();
            said += "|" + held.n + " " + panel.getAttribute(PLACE) + " " + (a ? a.x + " " + a.y + " " + a.w + " " + a.h : "-")
                + " " + box.left + " " + box.top + " " + box.width + " " + box.height
                + " " + panel.scrollWidth + " " + panel.scrollHeight;
        }

        return said;
    }

    /** The state the last pass left the page in. */
    let settled = "";

    // Where the page stood as each panel began to open, until its first pass. A panel that says `autofocus` is focused
    // by the browser as it shows it, and focus scrolls it into view where the anchor rules alone left it: a menu taller
    // than the room under its trigger took the page with it, the trigger scrolled off and the menu past the top. The
    // page stays where the reader had it, as under Flux's; the pass below then places the panel inside the viewport.
    const opening = new Map<HTMLElement, number[]>();

    function stayPut(): void {
        opening.forEach(function (at, panel) {
            if (!isShown(panel)) {
                return; // not shown yet: asked again on the pass after it is
            }
            opening.delete(panel);
            if (panel.contains(doc.activeElement) && (view.scrollX !== at[0] || view.scrollY !== at[1])) {
                view.scrollTo(at[0], at[1]);
            }
        });
    }

    function run(): void {
        queued = false;
        stayPut();
        const panels: HTMLElement[] = [];
        open.forEach(function (_, panel) {
            if (!panel.isConnected || !isShown(panel)) {
                forget(panel);
            } else if (getComputedStyle(panel).getPropertyValue("--rask-place").trim() !== "none") {
                panels.push(panel);
                const held = open.get(panel)!;
                // A render may have drawn the trigger again as another element.
                if (held.anchor && !held.anchor.isConnected) {
                    held.anchor = anchorOf(panel);
                }
            }
        });
        // Nothing has moved since the last pass: the panels are where it left them, and placing them again is
        // not free. Measuring moves each one to the page's corner and back, and on a phone that relayout under
        // the finger cancels the hover the browser hands the trigger a moment after a tap (Chromium's
        // deferred tap, ~150 ms): the trigger lost its hover colour while its list was open, Flux's keeps it.
        // The ResizeObserver reports every panel once as it is observed, which asked for exactly such a pass.
        if (panels.length && state(panels) === settled) {
            return;
        }
        // Measured where nothing squeezes it: at the page's corner, as tall as it wants to be.
        const scrolled = panels.map(function (panel) { return panel.scrollTop; });
        write(panels.map(function (panel) { return rule(open.get(panel)!.n, "0 auto auto 0", null); }).join(""));
        const vw = doc.documentElement.clientWidth;
        const vh = doc.documentElement.clientHeight;
        const placing = panels.map(function (panel): Placing {
            const held = open.get(panel)!;
            const at = held.anchor ? held.anchor.getBoundingClientRect() : null;
            const a = at ? {x: at.left, y: at.top, w: at.width, h: at.height} : pointer();
            const box = sizeOf(panel);
            return {
                panel, n: held.n, place: panel.getAttribute(PLACE)!, anchored: !!held.anchor,
                a: !a || held.anchor === panel || (at && !at.width && !at.height) ? null : a,
                rtl: getComputedStyle(panel).direction === "rtl",
                natural: box, size: box, cap: null,
                frame: frameOf(panel), over: over(panel, held, box, vw, vh),
            };
        });
        const lands = function (p: Placing, free: boolean): string {
            if (!p.a) {
                return "";
            }
            const to = p.over ? {x: p.over.x, y: p.over.y, side: "none", align: "start", cap: null} : landing(p.place, p.a, p.size.w, p.size.h, vw, vh, p.rtl, free);
            p.cap = to.cap;
            p.side = to.side;
            p.align = to.align;
            p.inset = (to.y + view.scrollY) + "px auto auto " + (to.x + view.scrollX) + "px";
            return rule(p.n, p.inset, to.cap === null ? null : to.cap - p.frame);
        };
        // Then where it STANDS — where it last landed, or the first time where it HANGS at the side and alignment it
        // asks for: one by an edge is laid out in the room left there — squeezed, down to its min-width — and placed
        // at the size it has there, as Flux's is.
        let moving = placing.filter(function (p) { return p.a && p.anchored; });
        if (moving.length) {
            write(placing.map(function (p) {
                return p.a && p.anchored ? rule(p.n, landed.get(p.panel) ?? hangs(p, view.scrollX, view.scrollY), null) : "";
            }).join(""));
            for (const p of moving) {
                p.size = sizeOf(p.panel);
            }
        }
        // Where it lands it may be another width again, and is placed again at the width it has there until it
        // keeps one, as Flux's is each time its box changes: one turned to its trigger's end by the right edge of a
        // page that keeps a scrollbar's gutter loses the gutter's width a pass, down to its min-width (288 px to 192
        // in ten), so the passes are many — each a stylesheet written and one box read, and only by an edge.
        let rules = placing.map(function (p) { return lands(p, false); });
        for (let pass = 0; pass < 40 && moving.length; pass++) {
            write(rules.join(""));
            moving = moving.filter(resized);
            rules = placing.map(function (p) { return lands(p, false); });
        }
        write(rules.join(""));
        // Held to a height it scrolls in by a pixel or none: the height comes off (step 3).
        placing.forEach(function (p, i) {
            if (p.cap !== null && p.panel.scrollHeight - p.panel.clientHeight < 2 && /auto|scroll/.test(getComputedStyle(p.panel).overflowY)) {
                rules[i] = lands(p, true);
            }
        });
        write(rules.join(""));
        placing.forEach(function (p, i) {
            rests.set(p.panel, rules[i]);
            if (p.a && p.anchored && p.inset) {
                landed.set(p.panel, p.inset);
                said(p);
            }
        });
        // Measuring let a capped panel grow, and a box that no longer overflows forgets where it was scrolled to.
        panels.forEach(function (panel, i) {
            if (scrolled[i]) {
                panel.scrollTop = scrolled[i];
            }
        });
        settled = panels.length ? state(panels) : "";
    }

    function queue(): void {
        if (!queued && open.size) {
            queued = true;
            view.requestAnimationFrame(run);
        }
    }

    function track(panel: HTMLElement): void {
        leaving.delete(panel);
        if (!open.has(panel) && typeof CSSStyleSheet === "function" && doc.adoptedStyleSheets) {
            const anchor = anchorOf(panel);
            open.set(panel, {n: ++count, anchor});
            own(panel, PLACED);
            panel.setAttribute(PLACED, String(count));
            if (sizes) {
                sizes.observe(panel);
                if (anchor) {
                    sizes.observe(anchor);
                }
            }
        }
    }

    function placed(target: EventTarget | null): HTMLElement | null {
        return target instanceof HTMLElement && target.hasAttribute(PLACE) ? target : null;
    }

    // The same task as the open, which `toggle` is not. A popover a script shows is open by the time that
    // script is done, and is placed then; one the browser shows for a press is open by the next frame.
    listen("beforetoggle", function (e) {
        const panel = placed(e.target);
        if (panel && (e as ToggleEvent).newState === "open") {
            // Shut and opened again within one task raises no `toggle` for the shut: what was read of it then is not of now.
            if (open.has(panel)) {
                forget(panel);
            }
            opening.set(panel, [view.scrollX, view.scrollY]);
            track(panel);
            Promise.resolve().then(function () {
                if (isShown(panel)) {
                    run();
                }
            });
            queue();
        }
    }, true);

    listen("toggle", function (e) {
        const panel = placed(e.target);
        if (!panel) {
            return;
        }
        if (isShown(panel)) {
            track(panel); // open before the hooks arrived, or opened by something that raised no beforetoggle
        } else if (open.has(panel)) {
            forget(panel);
        }
        queue();
        if (!open.size) {
            write("");
        }
    }, true);

    // What scrolls inside a panel moves nothing the panel is placed against.
    listen("scroll", function (e) {
        let inside = false;
        open.forEach(function (_, panel) {
            inside = inside || (e.target instanceof Node && panel.contains(e.target));
        });
        if (!inside) {
            queue();
        }
    }, {capture: true, passive: true});
    view.addEventListener("resize", queue);

    // One that was open before the hooks arrived: a render opened it with the page.
    const waiting = doc.querySelectorAll<HTMLElement>("[" + PLACE + "]");
    for (let i = 0; i < waiting.length; i++) {
        if (isShown(waiting[i])) {
            track(waiting[i]);
        }
    }
    queue();
}
