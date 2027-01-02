// The corner the toasts stand in (data-rask-toaster="<how many are seen>"): the newest in front, the others behind it, and all of them opened out
// under the pointer or the keyboard. What shadcn's classes read is written here: a toast's place and height as `--toast-…`, its state as `data-…`.
// The rules are Base UI's (MIT), whose script does this for shadcn.
//
// THE CHILDREN are the toasts the page draws, newest first. Their countdown is data-rask-dismiss-after's (rask-dom.ts), and a pointer over any
// of them holds it for all (data-rask-dismiss-scope, rask-toast.ts); here the keyboard, a finger and a window left alone hold it too.
//
// GOING. A render takes a toast out of the page in one step, and a press on its cross is answered a round trip later. What the reader sees leave is
// a copy: it is made at the press, or, where the page took the toast away itself, from what was taken. It is the browser's own (data-rask-managed),
// so no render meets it. The toast pressed is hidden meanwhile, and is there again if the page keeps it after all.
//
// UNDER A DIALOG. While a modal dialog is open the browser lets nobody press, focus or hear what is outside it, a popover over it too. So the corner
// stands in the dialog on top for as long as that is open, and is back where the page drew it while a render is carried out (`seam.lent`).

import {disown, listen, near, own, seam, setShown, isShown, unasked} from "../rask-owned.js";
import {along, damped, settled, transformOf, turned, type Direction, type Point} from "./lib/swipe.js";

const TOASTER = "[data-rask-toaster]";
const DISMISS = "[data-rask-dismiss]";
const COPY = "data-rask-managed";
const EXPANDED = "data-expanded";
const RELEASE = "rask-release";

/** How long a toast that was pressed away is hidden before the page's silence means that it stays. */
const ANSWER_MS = 2500;

/** How far a finger takes a toast before letting go puts it away, and how far back is a change of mind. */
const FAR = 40;
const BACK = 10;

/** The ways a finger may put a toast away: to the edge it stands at, and to the side where it stands at one. */
function waysOf(corner: Element): Direction[] {
    const at = (corner.getAttribute("data-position") || "bottom-right").split("-");
    const ways: Direction[] = [at[0] === "top" ? "up" : "down"];
    if (at[1] === "left" || at[1] === "right") ways.push(at[1]);
    return ways;
}

interface Corner {
    hovered: boolean;
    focused: boolean;
    /** The pointer left while a toast was going: the stack closes when it is gone. */
    leaving: boolean;
    /** What had the focus before the reader came to the toasts. */
    from: HTMLElement | null;
    /** The dialogs it stands over already. */
    over: WeakSet<Element>;
    /** Where the page drew it, while it stands in a dialog. */
    home: Comment | null;
}

const corners = new WeakMap<Element, Corner>();
/** The corners that stand in a dialog now: one a script took out of the page has to be found too. */
const lent = new Set<HTMLElement>();
/** Toasts pressed away, until the page takes them. */
const going = new WeakMap<Element, number>();
let away = document.hidden; // the window is not the one in use, or the page was opened in the background and nobody has seen it yet

function of(corner: Element): Corner {
    let state = corners.get(corner);
    if (!state) {
        corners.set(corner, state = {hovered: false, focused: false, leaving: false, from: null, over: new WeakSet<Element>(), home: null});
    }
    return state;
}

function hold(el: Element, name: string, value: string | null): void {
    own(el, name);
    if (value === null) el.removeAttribute(name); else if (el.getAttribute(name) !== value) el.setAttribute(name, value);
}

function toasts(corner: Element): HTMLElement[] {
    return Array.from(corner.children).filter(function (child): child is HTMLElement {
        return child instanceof HTMLElement && !child.hasAttribute(COPY) && !child.hasAttribute("data-rask-toaster-said") && !going.has(child);
    });
}

function copies(corner: Element): Element[] {
    return Array.from(corner.children).filter(child => child.hasAttribute(COPY));
}

function say(corner: Element, type: "rask-hold" | "rask-release"): void {
    for (const toast of toasts(corner)) toast.dispatchEvent(new Event(type));
}

function set(el: HTMLElement, name: string, value: string): void {
    if (el.style.getPropertyValue(name) !== value) {
        own(el, "style");
        el.style.setProperty(name, value);
    }
}

function heightOf(toast: HTMLElement): number {
    const before = toast.style.height;
    toast.style.height = "auto";
    const height = toast.offsetHeight;
    toast.style.height = before;
    return height;
}

/** Everything a toast's look depends on, from the toasts that are there now. */
function arrange(corner: HTMLElement): void {
    const state = of(corner);
    const all = toasts(corner);
    if (all.length || copies(corner).length) promote(corner, state); else shut(corner, state);
    const open = state.hovered || state.focused;
    const seen = Number(corner.getAttribute("data-rask-toaster")) || 3;
    const heights = all.map(heightOf);
    let above = 0;
    all.forEach((toast, index) => {
        const content = toast.querySelector("[data-slot=toast-content]");
        const isPast = index >= seen;
        set(toast, "--toast-index", "" + index);
        set(toast, "--toast-offset-y", above + "px");
        set(toast, "--toast-height", heights[index] + "px");
        hold(toast, "data-limited", isPast ? "" : null);
        hold(toast, "inert", isPast ? "" : null);
        hold(toast, EXPANDED, open ? "" : null);
        if (content) {
            hold(content, "data-behind", index > 0 ? "" : null);
            hold(content, EXPANDED, open ? "" : null);
        }
        // The words beside the toasts said it at once; it is said again only to a reader who is on it.
        if (toast.getAttribute("role") === "alertdialog") hold(toast, "aria-hidden", state.focused ? null : "true");
        above += heights[index];
    });
    if (heights.length) set(corner, "--toast-frontmost-height", heights[0] + "px");
    hold(corner, EXPANDED, open ? "" : null);
    // A toast's time is the time it is seen.
    say(corner, open || away || isUnseen(corner) ? "rask-hold" : RELEASE);
}

/** The modal dialogs that are open, the one opened last at the end. */
const dialogsOpen: HTMLDialogElement[] = [];

function topmost(): HTMLDialogElement | null {
    document.querySelectorAll<HTMLDialogElement>("dialog:modal").forEach(one => { if (dialogsOpen.indexOf(one) < 0) dialogsOpen.push(one); });
    for (let i = dialogsOpen.length - 1; i >= 0; i--) {
        if (dialogsOpen[i].isConnected && dialogsOpen[i].matches(":modal")) return dialogsOpen[i];
        dialogsOpen.splice(i, 1);
    }
    return null;
}

/** Moves the corner as it is, shown and focused, in one step. */
function carry(corner: HTMLElement, to: Node, before: Node | null): void {
    const into = to as Node & {moveBefore?: (node: Node, before: Node | null) => void};
    // It moves within one document only: a script may have taken the dialog out that the corner stood in.
    if (into.moveBefore && corner.isConnected && to.isConnected) {
        into.moveBefore(corner, before);
        return;
    }
    // Taken out and put in: the browser hides it and takes the focus away meanwhile.
    const active = document.activeElement;
    const wasShown = isShown(corner);
    to.insertBefore(corner, before);
    if (wasShown) still(corner, () => { setShown(corner, true); });
    if (active instanceof HTMLElement && corner.contains(active)) unasked(() => { active.focus({preventScroll: true}); });
}

function home(corner: HTMLElement): void {
    const stood = of(corner).home;
    if (!stood) return;
    of(corner).home = null;
    lent.delete(corner);
    if (stood.parentNode) carry(corner, stood.parentNode, stood);
    stood.remove();
}

/** Into the dialog on top, while it holds a toast; else where the page drew it. */
function stage(corner: HTMLElement): void {
    const dialog = toasts(corner).length || copies(corner).length ? topmost() : null;
    if (corner.parentNode === dialog && of(corner).home) return;
    if (dialog && dialog.contains(of(corner).home || corner) && !of(corner).home) return; // drawn in it
    home(corner);
    if (dialog && corner.parentNode) {
        const stood = document.createComment("");
        corner.parentNode.insertBefore(stood, corner);
        of(corner).home = stood;
        lent.add(corner);
        carry(corner, dialog, null);
    }
}

/** Nothing in it comes in anew while `act` runs: each stands where it stood. */
function still(corner: HTMLElement, act: () => void): void {
    const held = Array.from(corner.children) as HTMLElement[];
    held.forEach(one => { one.style.transition = "none"; });
    act();
    void corner.offsetHeight;
    held.forEach(one => { one.style.transition = ""; });
}

/** What has the focus in a corner that is brought home for a render: there, outside the open dialog, nothing can have it. */
let focused: HTMLElement | null = null;

seam.lent = {
    home() {
        const active = document.activeElement;
        focused = active instanceof HTMLElement && near(active, TOASTER) ? active : null;
        lent.forEach(home);
    },
    away() {
        const back = focused;
        focused = null;
        every(stage);
        if (back && back.isConnected && document.activeElement !== back) unasked(() => { back.focus({preventScroll: true}); });
    },
};

let again = 0;

/** Whether the browser has not shown `corner`, though it could. */
function isUnseen(corner: HTMLElement): boolean {
    return "popover" in corner && !isShown(corner);
}

/** Over everything there is: a dialog opened since is over it, until it is shown again. */
function promote(corner: HTMLElement, state: Corner): void {
    stage(corner);
    const dialogs = document.querySelectorAll("dialog:modal");
    const under = Array.from(dialogs).some(dialog => !state.over.has(dialog));
    if (isShown(corner) && under) {
        still(corner, () => {
            setShown(corner, false);
            setShown(corner, true);
        });
    } else {
        setShown(corner, true);
    }
    dialogs.forEach(dialog => { state.over.add(dialog); });
    // A browser that is busy, or in the middle of something, returns from the call and has shown nothing: it is asked until it has, or no toast is left. A page
    // nobody sees waits to be seen (visibilitychange).
    window.clearTimeout(again);
    if (isUnseen(corner) && !document.hidden) again = window.setTimeout(() => { if (corner.isConnected) arrange(corner); }, 50);
}

function shut(corner: HTMLElement, state: Corner): void {
    home(corner);
    setShown(corner, false);
    state.hovered = state.focused = state.leaving = false;
    state.over = new WeakSet<Element>();
}

function hovers(corner: HTMLElement, over: boolean): void {
    const state = of(corner);
    if (over) {
        state.leaving = false;
        if (!state.hovered) {
            state.hovered = true;
            arrange(corner);
        }
        return;
    }
    if (!state.hovered) return;
    if (copies(corner).length || swipe) {
        state.leaving = true;
        return;
    }
    state.hovered = state.leaving = false;
    arrange(corner);
    if (!state.focused && !away) say(corner, RELEASE);
}

/** The copy of `toast` that is seen to go. `hidden`: the toast is still in the page, and is not to be seen. */
function goes(corner: HTMLElement, toast: HTMLElement, hidden: boolean): void {
    const copy = toast.cloneNode(true) as HTMLElement;
    for (const el of [copy as Element].concat(Array.from(copy.querySelectorAll("*")))) {
        el.removeAttribute("id");
        for (const name of el.getAttributeNames()) {
            if (name.indexOf("data-rask-") === 0) el.removeAttribute(name);
        }
    }
    copy.setAttribute(COPY, "");
    copy.setAttribute("aria-hidden", "true");
    copy.setAttribute("inert", "");
    copy.removeAttribute("tabindex");
    // It stands where the toast stood, and doesn't come in anew.
    copy.style.transition = "none";
    corner.append(copy);
    if (hidden) {
        own(toast, "style");
        toast.style.display = "none";
    }
    void copy.offsetHeight;
    copy.style.transition = "";
    copy.setAttribute("data-ending-style", "");
    arrange(corner);
    settled(copy, () => {
        copy.remove();
        if (of(corner).leaving) hovers(corner, false); else arrange(corner);
    });
}

/** Where the focus goes when what had it is put away: to the next toast, or back to where the reader came from. */
function handOn(corner: HTMLElement, toast: HTMLElement): void {
    if (!toast.contains(document.activeElement)) return;
    const all = toasts(corner);
    const at = all.indexOf(toast);
    const next = all.slice(at + 1).concat(all.slice(0, Math.max(at, 0)).reverse()).find(one => one !== toast && !one.inert);
    const back = of(corner).from;
    const to = of(corner).focused && next || (back && back.isConnected ? back : null);
    if (to) to.focus({preventScroll: true}); else (document.activeElement as HTMLElement).blur();
}

/** A toast's cross was pressed, by the reader, by a swipe or by its time: seen to go now, answered by the page later. */
function pressedAway(corner: HTMLElement, toast: HTMLElement): void {
    if (going.has(toast)) return;
    handOn(corner, toast);
    going.set(toast, window.setTimeout(() => {
        going.delete(toast);
        if (toast.isConnected) {
            toast.style.display = "";
            arrange(corner);
        }
    }, ANSWER_MS));
    goes(corner, toast, true);
}

// ----- The swipe -----------------------------------------------------------------------------------------------

interface Swipe {
    toast: HTMLElement;
    corner: HTMLElement;
    pointer: number;
    start: Point | null;
    turn: Point;
    from: Point & {scale: number};
    axis: "x" | "y" | null;
    way: Direction | null;
    furthest: number;
    changedMind: boolean;
    by: Point;
}

let swipe: Swipe | null = null;

function swipes(e: PointerEvent): void {
    const s = swipe;
    if (!s || e.pointerId !== s.pointer) return;
    e.preventDefault();
    const at = {x: e.clientX, y: e.clientY};
    // The first move is where it starts: a phone sends it some way after the press.
    s.turn = s.start ? turned(s.turn, at, {x: e.movementX, y: e.movementY}) : at;
    s.start = s.start || at;
    const ways = waysOf(s.corner);
    const by = {x: at.x - s.start.x, y: at.y - s.start.y};
    if (!s.axis && Math.hypot(by.x, by.y) >= 1) s.axis = Math.abs(by.x) > Math.abs(by.y) ? "x" : "y";
    if (!s.axis) return;
    if (!s.way) {
        const way: Direction = s.axis === "x" ? by.x > 0 ? "right" : "left" : by.y > 0 ? "down" : "up";
        if (ways.indexOf(way) >= 0) {
            s.way = way;
            s.furthest = along(way, by);
            hold(s.toast, "data-swipe-direction", way);
        }
    } else {
        const since = along(s.way, {x: at.x - s.turn.x, y: at.y - s.turn.y});
        s.furthest = Math.max(s.furthest, along(s.way, by));
        if (since > FAR) s.changedMind = false; else if (s.furthest - along(s.way, by) >= BACK) s.changedMind = true;
    }
    const soft = damped(by, ways);
    s.by = {x: s.axis === "x" ? soft.x : 0, y: s.axis === "y" ? soft.y : 0};
    own(s.toast, "style");
    s.toast.style.transition = "none";
    s.toast.style.transform = "translateX(" + (s.from.x + s.by.x) + "px) translateY(" + (s.from.y + s.by.y) + "px) scale(" + s.from.scale + ")";
    set(s.toast, "--toast-swipe-movement-x", s.by.x + "px");
    set(s.toast, "--toast-swipe-movement-y", s.by.y + "px");
}

function swiped(e: PointerEvent): void {
    const s = swipe;
    if (!s || e.pointerId !== s.pointer) return;
    swipe = null;
    const gone = e.type === "pointerup" && !s.changedMind && s.way !== null && along(s.way, s.by) > FAR;
    s.toast.style.transform = "";
    if (gone) {
        s.toast.querySelector<HTMLElement>(DISMISS)?.click();
    } else if (s.start) {
        void s.toast.offsetHeight;
        set(s.toast, "--toast-swipe-movement-x", "0px");
        set(s.toast, "--toast-swipe-movement-y", "0px");
        hold(s.toast, "data-swipe-direction", null);
        disown(s.toast, "data-swipe-direction");
    }
    s.toast.style.transition = "";
    if (of(s.corner).leaving) hovers(s.corner, false);
}

// ----- What the reader does --------------------------------------------------------------------------------------

function cornerOf(target: EventTarget | null): HTMLElement | null {
    return near(target, TOASTER);
}

function toastOf(target: EventTarget | null, corner: Element): HTMLElement | null {
    let el = target instanceof Element ? target : null;
    while (el && el.parentElement !== corner) el = el.parentElement;
    return el instanceof HTMLElement && !el.hasAttribute(COPY) ? el : null;
}

function every(act: (corner: HTMLElement) => void): void {
    document.querySelectorAll<HTMLElement>(TOASTER).forEach(act);
}

listen("mouseover", e => {
    const corner = cornerOf(e.target);
    if (corner) hovers(corner, true);
    // Also when the toast under the pointer went: the browser says nothing of having left it.
    every(other => { if (other !== corner) hovers(other, false); });
}, {capture: true, passive: true});

listen("mouseout", e => {
    const corner = cornerOf(e.target);
    if (corner && !e.relatedTarget) hovers(corner, false);
}, {capture: true, passive: true});

/** Words that scroll in their toast are scrolled, not swiped. */
function scrolls(target: Element, toast: Element): boolean {
    for (let at: Element | null = target; at && at !== toast; at = at.parentElement) {
        if (at.scrollHeight > at.clientHeight && getComputedStyle(at).overflowY === "auto") return true;
    }
    return false;
}

listen("pointerdown", e => {
    const corner = cornerOf(e.target);
    if (e.pointerType === "touch") {
        every(other => {
            if (other === corner) return;
            of(other).focused = false;
            of(other).hovered = true;
            hovers(other, false);
        });
    }
    if (!corner) return;
    const active = document.activeElement;
    if (active instanceof HTMLElement && !corner.contains(active)) of(corner).from = active === document.body ? null : active;
    const toast = toastOf(e.target, corner);
    if (!toast || e.button !== 0 || (e.target as Element).closest("button,a,input,textarea,[role=button],[data-swipe-ignore]") || scrolls(e.target as Element, toast)) return;
    hovers(corner, true);
    const at = {x: e.clientX, y: e.clientY};
    swipe = {toast, corner, pointer: e.pointerId, start: null, turn: at, from: transformOf(toast), axis: null, way: null, furthest: 0, changedMind: false, by: {x: 0, y: 0}};
    try {
        toast.setPointerCapture(e.pointerId);
    } catch (err) {
        // a synthetic pointer has nothing to capture; the document hears it all the same
    }
}, true);
listen("pointermove", swipes, {capture: true, passive: false});
listen("pointerup", swiped, true);
listen("pointercancel", swiped, true);
// The page doesn't scroll under a finger that moves a toast.
listen("touchmove", e => { if (swipe && e.cancelable) e.preventDefault(); }, {capture: true, passive: false});

listen("click", e => {
    const corner = cornerOf(e.target);
    const toast = corner && toastOf(e.target, corner);
    if (corner && toast && near(e.target, DISMISS)) pressedAway(corner, toast);
});

listen("focusin", e => {
    const corner = cornerOf(e.target);
    if (!corner) return;
    const from = e.relatedTarget;
    if (from instanceof HTMLElement && !corner.contains(from)) of(corner).from = from;
    // A press with the mouse leaves the focus in a toast too, and opens nothing.
    if (!of(corner).focused && (e.target as Element).matches(":focus-visible")) {
        of(corner).focused = true;
        arrange(corner);
    }
}, true);

listen("focusout", e => {
    const corner = cornerOf(e.target);
    if (!corner || !of(corner).focused || (e.relatedTarget instanceof Node && corner.contains(e.relatedTarget))) return;
    of(corner).focused = false;
    arrange(corner);
    if (!of(corner).hovered && !away) say(corner, RELEASE);
}, true);

listen("keydown", e => {
    const corner = cornerOf(e.target);
    if (e.key === "Escape" && corner) {
        const toast = toastOf(e.target, corner);
        const cross = toast && toast.querySelector<HTMLElement>(DISMISS);
        if (cross) {
            e.preventDefault();
            cross.click();
        }
        return;
    }
    // F6 goes to the toasts and back, as between the panes of a window.
    const back = corner && (e.key === "F6" || (e.key === "Tab" && e.shiftKey && e.target === corner)) ? of(corner).from : null;
    if (back && back.isConnected) {
        e.preventDefault();
        back.focus({preventScroll: true});
        return;
    }
    if (e.key !== "F6" || corner || e.defaultPrevented) return;
    const to = Array.from(document.querySelectorAll<HTMLElement>(TOASTER)).find(one => toasts(one).length > 0);
    if (to) {
        e.preventDefault();
        of(to).from = document.activeElement instanceof HTMLElement ? document.activeElement : null;
        to.focus({preventScroll: true, focusVisible: true} as FocusOptions);
        of(to).focused = true;
        arrange(to);
    }
}, true);

window.addEventListener("blur", () => {
    away = true;
    every(corner => { say(corner, "rask-hold"); });
});
window.addEventListener("focus", () => {
    away = false;
    every(arrange);
});
listen("visibilitychange", () => {
    away = document.hidden;
    every(arrange);
});
window.addEventListener("resize", () => { every(arrange); });

// A dialog opens over the toasts, or the one they stand in is closed.
for (const name of ["toggle", "close"] as const) {
    listen(name, e => {
        if (!(e.target instanceof HTMLDialogElement)) return;
        const at = dialogsOpen.indexOf(e.target);
        if (at >= 0 && !e.target.open) dialogsOpen.splice(at, 1);
        every(corner => { if (isShown(corner) || of(corner).home) arrange(corner); });
    }, true);
}

// ----- What the page does ------------------------------------------------------------------------------------------

new MutationObserver(records => {
    const changed = new Set<HTMLElement>();
    for (const record of records) {
        const corner = near(record.target instanceof Element ? record.target : record.target.parentElement, TOASTER);
        if (corner && !near(record.target instanceof Element ? record.target : record.target.parentElement, "[" + COPY + "]")) {
            changed.add(corner);
            if (record.target === corner) {
                record.removedNodes.forEach(gone => {
                    if (!(gone instanceof HTMLElement) || gone.hasAttribute(COPY) || gone.isConnected) return;
                    const pressed = going.get(gone);
                    if (pressed) {
                        window.clearTimeout(pressed);
                        going.delete(gone);
                    } else if (corner.isConnected) {
                        goes(corner, gone, false);
                    }
                });
            }
        }
        record.addedNodes.forEach(added => {
            if (!(added instanceof HTMLElement)) return;
            if (added.matches(TOASTER)) changed.add(added);
            added.querySelectorAll<HTMLElement>(TOASTER).forEach(one => { changed.add(one); });
        });
    }
    lent.forEach(corner => { if (!corner.isConnected) changed.add(corner); });
    changed.forEach(arrange);
}).observe(document.documentElement, {subtree: true, childList: true, characterData: true});

every(arrange);
