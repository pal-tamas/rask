// A drawer (data-rask-drawer="down", the swipe that puts it away): a panel from the edge of the screen, a <dialog> or, where the page behind it
// stays in use, a popover. What shadcn's classes read is written here: how far it is swiped, where it rests, and how many drawers stand in front of
// it, as `--drawer-…` and `data-…`. The rules are Base UI's (MIT), whose script does this for shadcn.
//
// THE STACK. A drawer inside another one is drawn in front of it, and the one behind steps back: --nested-drawers counts how far. Base UI moves
// each to the end of the page; here the inner one stands inside the outer one's panel, so the parts of a panel that shadcn asks of the panel
// around them (its handle, its content) are told themselves.
//
// THE SWIPE. A finger takes it anywhere, once what it is on has no further to scroll that way; a mouse by what isn't content, so that words can be
// chosen. It is gone when it was thrown, or taken half its size.
//
// ITS HEIGHTS (data-rask-drawer-snaps="31rem 1"). It opens at the first, and a swipe leaves it at the nearest one, or puts it away.

import {disown, isShown, listen, own, setShown} from "../rask-owned.js";
import {along, damped, settled, transformOf, type Direction, type Point} from "./lib/swipe.js";

const DRAWER = "[data-rask-drawer]";

/** Px a drag has gone before it counts, px/ms that are a throw, and how much further a throw carries between two heights. */
const LEAST = 10;
const THROWN = 0.5;
const CARRIES = 300;
const FASTEST = 4;

/** How fast a drawer let go has to be for its way out to be shorter, and the ms that way takes: the part of 400 ms it is. */
const RELEASED = 0.2;
const SHORTEST = 80;
const LONGEST = 360;

/** Px a finger goes before it is known whether it scrolls across or swipes. */
const SLOP = 6;
const CLEARLY = 2;

const NOT_BY_MOUSE = "button,a,input,select,textarea,label,[role=button],[data-swipe-ignore],[data-slot=drawer-content]";

interface Snap {
    value: string;
    height: number;
    offset: number;
}

interface Drawer {
    popup: HTMLElement;
    viewport: HTMLElement;
    overlay: HTMLElement | null;
    way: Direction;
    /** Its own height, as it was before anything stood in front of it. */
    height: number;
    /** Which of its heights it rests at. */
    active: string | null;
    /** What the page last said of that. */
    told: string | null;
    /** One that stood in front of it is on its way out. */
    uncovering: boolean;
    /** It is on its way out itself, put there by a swipe. */
    swiped: boolean;
}

const drawers = new WeakMap<Element, Drawer>();

function of(root: Element): Drawer | null {
    const known = drawers.get(root);
    if (known && known.popup.isConnected) return known;
    const popup = root.querySelector<HTMLElement>("[data-slot=drawer-popup]");
    const viewport = popup && popup.closest<HTMLElement>("[data-slot=drawer-viewport]");
    if (!popup || !viewport) return null;
    const overlay = viewport.parentElement === root ? root.querySelector<HTMLElement>(":scope > [data-slot=drawer-overlay]") : null;
    const drawer: Drawer = {
        popup, viewport, overlay, way: (root.getAttribute("data-rask-drawer") || "down") as Direction,
        height: 0, active: known ? known.active : null, told: known ? known.told : null, uncovering: false, swiped: false,
    };
    drawers.set(root, drawer);
    return drawer;
}

function isOpen(root: Element): boolean {
    return root instanceof HTMLDialogElement ? root.open : isShown(root);
}

function hold(el: Element, name: string, value: string | null): void {
    own(el, name);
    if (value === null) el.removeAttribute(name); else if (el.getAttribute(name) !== value) el.setAttribute(name, value);
}

function set(el: HTMLElement | null, name: string, value: string | null): void {
    if (!el || el.style.getPropertyValue(name) === (value || "")) return;
    own(el, "style");
    if (value === null) el.style.removeProperty(name); else el.style.setProperty(name, value);
}

/** Says it of the panel and of the parts of it whose look asks. */
function say(drawer: Drawer, name: string, on: boolean): void {
    hold(drawer.popup, name, on ? "" : null);
    for (const part of Array.from(drawer.popup.children)) {
        if (part.matches("[data-slot=drawer-content],[data-slot=drawer-swipe-handle]")) hold(part, name, on ? "" : null);
    }
}

function behind(root: Element): Element | null {
    return root.parentElement ? root.parentElement.closest(DRAWER) : null;
}

function inFront(root: Element): Element[] {
    return Array.from(root.querySelectorAll(DRAWER)).filter(isOpen);
}

function clamp(value: number, least: number, most: number): number {
    return Math.min(Math.max(value, least), most);
}

// ----- Its heights -------------------------------------------------------------------------------------------------

function snapsOf(root: Element, drawer: Drawer): Snap[] {
    const said = (root.getAttribute("data-rask-drawer-snaps") || "").split(" ").filter(Boolean);
    const screen = drawer.viewport.offsetHeight;
    if (!drawer.height || !screen || drawer.way === "left" || drawer.way === "right") return [];
    const rem = parseFloat(getComputedStyle(document.documentElement).fontSize) || 16;
    const all: Snap[] = [];
    // From the last, which is the one kept of two that are as high.
    for (const value of said.reverse()) {
        const number = parseFloat(value);
        const px = number * (/rem$/.test(value) ? rem : /px$/.test(value) || number > 1 ? 1 : screen);
        const height = clamp(px, 0, Math.min(drawer.height, screen));
        if (isFinite(height) && !all.some(function (one) { return Math.abs(one.height - height) <= 1; })) {
            all.unshift({value, height, offset: drawer.height - height});
        }
    }
    return all;
}

function nearest(snaps: Snap[], offset: number): number {
    let at = 0;
    snaps.forEach(function (one, i) {
        if (Math.abs(one.offset - offset) < Math.abs(snaps[at].offset - offset)) at = i;
    });
    return at;
}

/** The height it rests at: where the reader left it, where the page says, or the first. */
function restOf(root: Element, drawer: Drawer, snaps: Snap[]): Snap | null {
    if (!snaps.length) return null;
    const told = root.getAttribute("data-rask-drawer-snap");
    if (told !== drawer.told) {
        drawer.told = told;
        drawer.active = told;
    }
    return snaps.find(function (one) { return one.value === drawer.active; }) || snaps[0];
}

/** How far the page is let through at rest: from none at the highest of its heights to all of it at the next. */
function between(snaps: Snap[], offset: number): number | null {
    if (snaps.length < 2) return null;
    const offsets = snaps.map(function (one) { return one.offset; }).sort(function (a, b) { return a - b; });
    return clamp((offset - offsets[0]) / (offsets[1] - offsets[0]), 0, 1);
}

function rests(root: Element, drawer: Drawer): void {
    const snaps = snapsOf(root, drawer);
    const at = restOf(root, drawer, snaps);
    if (!at) return;
    set(drawer.popup, "--drawer-snap-point-offset", (drawer.way === "up" ? -at.offset : at.offset) + "px");
    hold(drawer.popup, "data-expanded", at.value === "1" ? "" : null);
    if (drag === null || drag.root !== root) set(drawer.overlay, "--drawer-swipe-progress", "" + (between(snaps, at.offset) || 0));
}

/** The reader left it at another height: the page hears of it. */
function leaves(root: Element, drawer: Drawer, value: string): void {
    if (drawer.active === value) return;
    drawer.active = value;
    const field = root.querySelector<HTMLInputElement>(":scope > input[data-rask-drawer-snapped]");
    if (field) {
        field.value = value;
        field.dispatchEvent(new Event("change", {bubbles: true}));
    }
}

// ----- The stack ---------------------------------------------------------------------------------------------------

function arrange(root: Element): void {
    const drawer = of(root);
    if (!drawer || !isOpen(root)) return;
    const front = inFront(root);
    const covered = front.length > 0 || drawer.uncovering;
    // Under another it is as high as that one: its own height is the one from before.
    if (!covered || !drawer.height) drawer.height = drawer.popup.offsetHeight;
    const first = front.length ? of(front[front.length - 1]) : null;
    if (first && !first.height) first.height = first.popup.offsetHeight;
    set(drawer.popup, "--nested-drawers", "" + front.length);
    set(drawer.popup, "--drawer-height", covered ? drawer.height + "px" : null);
    set(drawer.popup, "--drawer-frontmost-height", (first ? first.height : drawer.height) + "px");
    say(drawer, "data-nested-drawer-open", front.length > 0);
    rests(root, drawer);
}

function arrangeAll(): void {
    document.querySelectorAll(DRAWER).forEach(arrange);
}

const sizes = typeof ResizeObserver === "function" ? new ResizeObserver(function (entries) {
    for (const entry of entries) {
        const root = entry.target.closest(DRAWER);
        if (root && !(drag && drag.root === root)) arrange(root);
    }
}) : null;

/** Follows it from the moment it is open. */
function begins(root: HTMLElement): void {
    const drawer = of(root);
    if (!drawer) return;
    drawer.height = 0;
    drawer.told = null;
    drawer.active = null;
    rested(drawer);
    sizes?.observe(drawer.popup);
    root.addEventListener("touchstart", touched, {passive: true});
    root.addEventListener("touchmove", fingers, {passive: false});
    root.addEventListener("touchend", lifted);
    root.addEventListener("touchcancel", lifted);
    arrange(root);
    for (let at = behind(root); at; at = behind(at)) arrange(at);
}

function ends(root: HTMLElement): void {
    const drawer = of(root);
    if (!drawer) return;
    sizes?.unobserve(drawer.popup);
    root.removeEventListener("touchstart", touched);
    root.removeEventListener("touchmove", fingers);
    root.removeEventListener("touchend", lifted);
    root.removeEventListener("touchcancel", lifted);
    if (drag && drag.root === root) drag = null;
    set(drawer.popup, "--drawer-height", drawer.height ? drawer.height + "px" : null);
    const back = behind(root);
    const under = back && of(back);
    if (under) under.uncovering = true;
    for (let at = back; at; at = behind(at)) arrange(at);
    settled(drawer.popup, function () {
        if (under) {
            under.uncovering = false;
            arrange(back!);
        }
        if (!isOpen(root)) {
            rested(drawer);
            set(drawer.popup, "--drawer-height", null);
        }
    });
}

/** As if nobody had touched it. */
function rested(drawer: Drawer): void {
    drawer.swiped = false;
    drawer.popup.style.transition = "";
    drawer.popup.style.transform = "";
    set(drawer.popup, "--drawer-swipe-movement-x", "0px");
    set(drawer.popup, "--drawer-swipe-movement-y", "0px");
    for (const el of [drawer.popup, drawer.overlay]) {
        if (!el) continue;
        set(el, "--drawer-swipe-strength", "1");
        el.removeAttribute("data-ending-style");
        disown(el, "data-ending-style");
    }
    set(drawer.popup, "--drawer-swipe-progress", "0");
    set(drawer.overlay, "--drawer-swipe-progress", "0");
}

/** Closed as Escape closes it: the page may refuse. */
function dismiss(root: HTMLElement): boolean {
    if (root instanceof HTMLDialogElement) {
        if (root.dispatchEvent(new Event("cancel", {cancelable: true})) && root.open) root.close();
    } else {
        setShown(root, false);
    }
    return !isOpen(root);
}

// ----- The swipe ---------------------------------------------------------------------------------------------------

interface Drag {
    root: HTMLElement;
    drawer: Drawer;
    pointer: number | null;
    /** The first move is where it starts: a phone sends it some way after the press. */
    start: Point | null;
    startTime: number;
    from: Point & {scale: number};
    size: number;
    snaps: Snap[];
    rest: number;
    way: Direction | null;
    by: Point;
    /** The last place it was seen at, and how fast it came there. */
    last: Point & {time: number} | null;
    stood: boolean;
    speed: Point;
    /** The drawers behind it have been told. */
    felt: boolean;
}

let drag: Drag | null = null;

const OPPOSITE: Record<Direction, Direction> = {up: "down", down: "up", left: "right", right: "left"};

function starts(root: HTMLElement, pointer: number | null, time: number): void {
    const drawer = of(root)!;
    const snaps = snapsOf(root, drawer);
    const rest = restOf(root, drawer, snaps);
    const across = drawer.way === "left" || drawer.way === "right";
    drag = {
        root, drawer, pointer, start: null, startTime: time, from: transformOf(drawer.popup), size: across ? drawer.popup.offsetWidth : drawer.popup.offsetHeight,
        snaps, rest: rest ? rest.offset : 0, way: null, by: {x: 0, y: 0}, last: null, stood: false, speed: {x: 0, y: 0}, felt: false,
    };
    own(drawer.popup, "style");
    say(drawer, "data-swiping", true);
    if (drawer.overlay) hold(drawer.overlay, "data-swiping", "");
    drawer.popup.style.transition = "none";
    follow(drag);
}

/** Draws it where the finger has it. */
function follow(d: Drag): void {
    const popup = d.drawer.popup;
    if (d.snaps.length && d.drawer.way === "down") {
        // Past the highest it gives only a little.
        const past = d.rest + d.by.y;
        popup.style.transform = "";
        set(popup, "--drawer-swipe-movement-y", (past >= 0 ? d.by.y : -Math.sqrt(-past) - d.rest) + "px");
        return;
    }
    popup.style.transform = "translate3d(" + (d.from.x + d.by.x) + "px," + (d.from.y + d.by.y) + "px,0) scale(" + d.from.scale + ")";
    set(popup, "--drawer-swipe-movement-x", d.by.x + "px");
    set(popup, "--drawer-swipe-movement-y", d.by.y + "px");
}

function moves(d: Drag, at: Point, time: number): void {
    if (!d.start) {
        d.start = at;
        d.startTime = time;
    }
    const way = d.drawer.way;
    const raw = {x: at.x - d.start.x, y: at.y - d.start.y};
    const ways = d.snaps.length ? [way, OPPOSITE[way]] : [way];
    if (!d.way) {
        const to: Direction = Math.abs(raw.x) >= Math.abs(raw.y) ? raw.x > 0 ? "right" : "left" : raw.y > 0 ? "down" : "up";
        if (ways.indexOf(to) >= 0) d.way = to;
    }
    const soft = damped(raw, ways);
    const across = way === "left" || way === "right";
    d.by = {x: across ? soft.x : 0, y: across ? 0 : soft.y};
    timed(d, time);
    follow(d);
    const gone = along(way, d.by);
    let progress = clamp(gone / (d.size * (d.from.scale || 1)), 0, 1);
    if (d.snaps.length > 1) {
        progress = between(d.snaps, clamp(d.rest + gone, 0, d.drawer.height)) || 0;
    }
    if (Math.abs(gone) >= LEAST) d.felt = true;
    set(d.drawer.overlay, "--drawer-swipe-progress", "" + progress);
    if (d.felt) feels(d.root, true, progress);
}

/** The drawers behind come forward as this one goes. */
function feels(root: Element, on: boolean, progress: number): void {
    for (let at = behind(root); at; at = behind(at)) {
        const drawer = of(at);
        if (!drawer) continue;
        say(drawer, "data-nested-drawer-swiping", on);
        set(drawer.popup, "--drawer-swipe-progress", "" + progress);
    }
}

function timed(d: Drag, time: number): void {
    const last = d.last;
    if (last && time > last.time) {
        // Some phones send one last move that goes nowhere: what counts is the one before it.
        const stands = Math.abs(d.by.x - last.x) < 1 && Math.abs(d.by.y - last.y) < 1;
        const skipped = stands && !d.stood;
        d.stood = stands;
        if (skipped) return;
        const ms = Math.max(time - last.time, 4);
        d.speed = {x: (d.by.x - last.x) / ms, y: (d.by.y - last.y) / ms};
    }
    d.last = {x: d.by.x, y: d.by.y, time};
}

function lets(d: Drag, time: number): void {
    drag = null;
    const drawer = d.drawer;
    say(drawer, "data-swiping", false);
    if (drawer.overlay) hold(drawer.overlay, "data-swiping", null);
    const ms = Math.max(time - d.startTime, 50);
    const gone = along(drawer.way, d.by);
    const average = gone / ms;
    const held = !d.last || time - d.last.time > 80;
    const speed = held ? 0 : along(drawer.way, d.speed);
    const verdict = d.snaps.length ? restsAt(d, gone, speed, average) : d.way !== null && gone > 0 && (average >= THROWN || gone > Math.max(d.size / 2, LEAST));
    if (verdict === true) {
        goes(d, gone, speed || average);
        return;
    }
    if (d.felt) feels(d.root, false, 0);
    drawer.popup.style.transition = "";
    drawer.popup.style.transform = "";
    set(drawer.popup, "--drawer-swipe-movement-x", "0px");
    set(drawer.popup, "--drawer-swipe-movement-y", "0px");
    set(drawer.overlay, "--drawer-swipe-progress", "0");
    if (verdict !== false) leaves(d.root, drawer, verdict.value);
    rests(d.root, drawer);
}

/** Which of its heights it comes to rest at; true when it goes. */
function restsAt(d: Drag, gone: number, speed: number, average: number): Snap | true {
    const height = d.drawer.height;
    // A finger that slips back as it lifts has not changed its mind.
    if (Math.abs(gone) >= LEAST && speed && Math.sign(speed) !== Math.sign(gone)) speed = average;
    const isThrown = Math.abs(speed) >= THROWN;
    const dragged = clamp(d.rest + gone, 0, height);
    const oneByOne = d.root.hasAttribute("data-rask-drawer-sequential");
    let to = oneByOne || !isThrown ? dragged : clamp(dragged + clamp(speed, -FASTEST, FASTEST) * CARRIES, 0, height);
    const ordered = d.snaps.slice().sort(function (a, b) { return a.offset - b.offset; });
    let at = nearest(ordered, to);
    if (oneByOne && isThrown && gone && Math.sign(speed) === Math.sign(gone)) {
        const now = nearest(ordered, d.rest);
        const next = clamp(now + Math.sign(gone), 0, ordered.length - 1);
        if (next === now && gone > 0) return d.way ? true : ordered[at];
        if (next !== now && (gone > 0 ? to < ordered[next].offset : to > ordered[next].offset)) {
            at = next;
            to = ordered[next].offset;
        }
    } else if (!oneByOne && speed >= THROWN && gone > 0) {
        return d.way ? true : ordered[at];
    }
    return Math.abs(to - height) < Math.abs(to - ordered[at].offset) && d.way ? true : ordered[at];
}

/** Lets it go on the way it was thrown, at the pace it was thrown with. */
function goes(d: Drag, gone: number, speed: number): void {
    const drawer = d.drawer;
    const left = d.size - (d.rest + gone);
    let strength = 1;
    if (left > 0 && speed > RELEASED) {
        const ms = clamp(left / clamp(speed, RELEASED, FASTEST), SHORTEST, LONGEST);
        strength = 0.1 + 0.9 * (ms - SHORTEST) / (LONGEST - SHORTEST);
    }
    drawer.swiped = true;
    for (const el of [drawer.popup, drawer.overlay]) {
        if (!el) continue;
        set(el, "--drawer-swipe-strength", "" + strength);
        hold(el, "data-ending-style", "");
    }
    if (d.felt) feels(d.root, false, 0);
    drawer.popup.style.transition = "";
    drawer.popup.style.transform = "";
    if (!dismiss(d.root)) {
        rested(drawer);
        rests(d.root, drawer);
    }
}

// ----- A finger, which may be scrolling ------------------------------------------------------------------------------

interface Finger {
    root: HTMLElement;
    from: Point;
    last: Point;
    /** What scrolls the way the drawer goes. */
    scrolls: Element | null;
    owner: "swipe" | "page" | null;
    isFree: boolean;
}

let finger: Finger | null = null;

function scroller(target: Element | null, until: Element, across: boolean): Element | null {
    for (let el = target; el && el !== until.parentElement; el = el.parentElement) {
        const style = getComputedStyle(el);
        const flows = across ? style.overflowX : style.overflowY;
        const room = across ? el.scrollWidth - el.clientWidth : el.scrollHeight - el.clientHeight;
        if ((flows === "auto" || flows === "scroll") && room > 0) return el;
    }
    return null;
}

/** Whether what scrolls has nothing left the way the finger goes. */
function isAtEdge(el: Element, way: Direction): boolean {
    if (way === "down") return el.scrollTop <= 0;
    if (way === "up") return el.scrollTop >= el.scrollHeight - el.clientHeight - 1;
    const isTurned = getComputedStyle(el).direction === "rtl";
    const gone = isTurned ? -el.scrollLeft : el.scrollLeft;
    return way === (isTurned ? "left" : "right") ? gone <= 0 : el.scrollWidth - el.clientWidth - Math.ceil(gone) <= 1;
}

function chooses(popup: Element): boolean {
    const field = document.activeElement;
    if ((field instanceof HTMLInputElement || field instanceof HTMLTextAreaElement) && popup.contains(field)
        && field.selectionStart !== null && field.selectionEnd !== null && field.selectionStart < field.selectionEnd) return true;
    const chosen = getSelection();
    return !!chosen && !chosen.isCollapsed && !!chosen.anchorNode && popup.contains(chosen.anchorNode);
}

function touched(e: TouchEvent): void {
    const root = (e.currentTarget as HTMLElement);
    const target = e.target instanceof Element ? e.target : null;
    const drawer = of(root);
    finger = null;
    if (!drawer || !target || target.closest(DRAWER) !== root || inFront(root).length || e.touches.length !== 1 || !drawer.popup.contains(target)
        || target.closest("input[type=range],[data-swipe-ignore]")) return;
    const across = drawer.way === "left" || drawer.way === "right";
    const at = {x: e.touches[0].clientX, y: e.touches[0].clientY};
    finger = {root, from: at, last: at, scrolls: scroller(target, drawer.popup, across), owner: scroller(target, drawer.popup, !across) ? null : "swipe", isFree: false};
}

function fingers(e: TouchEvent): void {
    const f = finger;
    if (!f || !e.touches.length || e.currentTarget !== f.root) return;
    const drawer = of(f.root)!;
    const at = {x: e.touches[0].clientX, y: e.touches[0].clientY};
    if (!drag) {
        if (chooses(drawer.popup)) return;
        const isLate = !e.cancelable; // the browser scrolls already
        const across = drawer.way === "left" || drawer.way === "right";
        if (!f.owner) {
            const on = Math.abs(across ? at.x - f.from.x : at.y - f.from.y);
            const aside = Math.abs(across ? at.y - f.from.y : at.x - f.from.x);
            f.owner = isLate || (aside >= SLOP && aside > on + CLEARLY) ? "page" : on >= SLOP ? "swipe" : null;
        }
        const step = {x: at.x - f.last.x, y: at.y - f.last.y};
        f.last = at;
        if (f.owner !== "swipe") return;
        if (f.scrolls && !f.isFree) {
            f.isFree = !isLate && along(drawer.way, step) > 0 && isAtEdge(f.scrolls, drawer.way);
            if (!f.isFree) return;
        }
        starts(f.root, null, e.timeStamp);
        // Let go of by what scrolls, or by the other axis, it has come some way already.
        if (f.scrolls || Math.hypot(f.from.x - at.x, f.from.y - at.y) >= SLOP) drag!.start = f.from;
    }
    if (drag && drag.root === f.root) {
        if (e.cancelable) e.preventDefault();
        moves(drag, at, e.timeStamp);
    }
}

function lifted(e: TouchEvent): void {
    if (!finger || e.currentTarget !== finger.root) return;
    finger = null;
    if (drag && drag.pointer === null) lets(drag, e.timeStamp);
}

// ----- A mouse -------------------------------------------------------------------------------------------------------

let outside: Element | null = null;

listen("pointerdown", function (e) {
    const target = e.target instanceof Element ? e.target : null;
    const root = target ? target.closest<HTMLElement>(DRAWER) : null;
    const drawer = root && of(root);
    outside = drawer && target === drawer.viewport ? target : null;
    if (!root || !drawer || !target || e.button !== 0 || e.pointerType === "touch" || !isOpen(root) || inFront(root).length
        || !drawer.popup.contains(target) || target.closest(NOT_BY_MOUSE)) return;
    const chosen = getSelection();
    if (chosen && !chosen.isCollapsed) chosen.removeAllRanges();
    starts(root, e.pointerId, e.timeStamp);
    try {
        drawer.popup.setPointerCapture(e.pointerId);
    } catch (err) {
        // a synthetic pointer has nothing to capture; the document hears it all the same
    }
}, true);

listen("pointermove", function (e) {
    if (!drag || drag.pointer !== e.pointerId) return;
    e.preventDefault();
    moves(drag, {x: e.clientX, y: e.clientY}, e.timeStamp);
}, {capture: true, passive: false});

function released(e: PointerEvent): void {
    if (drag && drag.pointer === e.pointerId) lets(drag, e.timeStamp);
}

listen("pointerup", released, true);
listen("pointercancel", released, true);

// A press beside the panel: both ends of it, and not the second of a double one, whose first opened it.
listen("click", function (e) {
    const viewport = outside;
    outside = null;
    if (!viewport || e.target !== viewport || e.detail > 1) return;
    const root = viewport.closest<HTMLElement>(DRAWER);
    if (root && !root.hasAttribute("data-rask-drawer-stays")) dismiss(root);
}, true);

// A popover that stays open under a press outside hears no Escape of its own.
listen("keydown", function (e) {
    if (e.key !== "Escape" || e.defaultPrevented || document.querySelector("dialog:modal")) return;
    const open = Array.from(document.querySelectorAll<HTMLElement>(DRAWER + "[popover=manual]")).filter(isShown);
    if (open.length) {
        e.preventDefault();
        dismiss(open[open.length - 1]);
    }
});

// ----- What the page does --------------------------------------------------------------------------------------------

listen("toggle", function (e) {
    const root = e.target;
    if (!(root instanceof HTMLElement) || !root.matches(DRAWER)) return;
    if (isOpen(root)) begins(root); else ends(root);
}, true);

window.addEventListener("resize", arrangeAll);

new MutationObserver(function (records) {
    if (records.some(function (one) { return one.target instanceof Element && (one.type === "attributes" || one.target.closest(DRAWER)); })) arrangeAll();
}).observe(document.documentElement, {subtree: true, childList: true, attributes: true, attributeFilter: ["data-rask-drawer-snap", "data-rask-drawer-snaps"]});

document.querySelectorAll<HTMLElement>(DRAWER).forEach(function (root) { if (isOpen(root)) begins(root); });
