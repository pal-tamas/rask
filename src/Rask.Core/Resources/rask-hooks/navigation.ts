// A row of links some of which open a panel (data-rask-navigation): opened by the pointer that rests on one, by a press and by the arrow down.
// The rules are Base UI's (MIT), whose script does this for shadcn.
//
// EACH ITEM HAS ITS OWN PANEL, a popover after its trigger, where the keyboard meets it: the browser opens it on a press and closes it on Escape, on
// a press outside and as the focus leaves it. Base UI has one panel for all, which glides from one item to the next. Here the next one opens where
// the last one stood, as large as it was, and glides to its own place and size, while what was in the last one is seen to go: a copy, the browser's
// own (data-rask-managed).

import {isShown, listen, near, own, setShown} from "../rask-owned.js";
import {settled, type Point} from "./lib/swipe.js";

const MENU = "[data-rask-navigation]";
const PANEL = "[data-rask-navigation-panel]";
const TRIGGER = "[data-slot=navigation-menu-trigger]";
const CONTENT = "[data-slot=navigation-menu-content]";
const STOPS = "a[href],button:not([disabled]),input,select,textarea,[tabindex]";

/** How long the pointer rests before a panel opens, how long it may be away before it closes, and how soon after it opened a press still means to open it. */
const RESTS = 50;
const AWAY = 50;
const PATIENT = 500;

let waits = 0; // for what the pointer is over to open, or for the panel to close
let hovered = 0; // when the pointer opened the one that is open
let quietly = false; // one takes over from another: neither comes nor goes by itself

/** The way from the trigger the pointer left to its panel: other triggers on it don't open. */
let way: Point[] | null = null;

function panelOf(trigger: Element): HTMLElement | null {
    return document.getElementById(trigger.getAttribute("popovertarget") || "");
}

function triggerOf(panel: Element): HTMLElement | null {
    return Array.from(document.querySelectorAll<HTMLElement>(TRIGGER)).find(function (one) { return one.getAttribute("popovertarget") === panel.id; }) || null;
}

function openIn(menu: Element): HTMLElement | null {
    return Array.from(menu.querySelectorAll<HTMLElement>(PANEL)).find(function (one) { return isShown(one) && one.closest(MENU) === menu; }) || null;
}

function parts(panel: HTMLElement): {popup: HTMLElement; viewport: HTMLElement; content: HTMLElement} | null {
    const popup = panel.firstElementChild as HTMLElement | null;
    const viewport = popup && popup.firstElementChild as HTMLElement | null;
    const content = viewport && viewport.querySelector<HTMLElement>(":scope > " + CONTENT + ":not([data-rask-managed])");
    return popup && viewport && content ? {popup, viewport, content} : null;
}

function size(panel: HTMLElement, popup: HTMLElement, width: number | null, height: number | null): void {
    own(panel, "style");
    own(popup, "style");
    for (const [el, name] of [[popup, "--popup"], [panel, "--positioner"]] as [HTMLElement, string][]) {
        if (width === null) el.style.removeProperty(name + "-width"); else el.style.setProperty(name + "-width", width + "px");
        if (height === null) el.style.removeProperty(name + "-height"); else el.style.setProperty(name + "-height", height + "px");
    }
}

function shows(trigger: HTMLElement, by: "pointer" | "key"): void {
    const panel = panelOf(trigger);
    const menu = trigger.closest(MENU);
    if (!panel || !menu || isShown(panel) || (trigger as HTMLButtonElement).disabled) return;
    const last = openIn(menu);
    if (by === "pointer") hovered = Date.now();
    if (last) takesOver(last, panel, trigger); else setShown(panel, true);
}

/** How often each panel has been on its way: a glide that another one took over cleans up nothing. */
const glides = new WeakMap<Element, number>();

/** `next` stands where `last` stood, and glides to where it belongs. */
function takesOver(last: HTMLElement, next: HTMLElement, trigger: HTMLElement): void {
    const from = parts(last);
    const to = parts(next);
    const before = triggerOf(last);
    if (!from || !to || !before) {
        setShown(next, true);
        return;
    }
    const was = last.getBoundingClientRect();
    const [width, height] = [from.popup.offsetWidth, from.popup.offsetHeight];
    const to_ = trigger.getBoundingClientRect().left - before.getBoundingClientRect().left;
    const direction = to_ > 0 ? "right" : "left";
    const copy = from.content.cloneNode(true) as HTMLElement;
    for (const el of [copy as Element].concat(Array.from(copy.querySelectorAll("*")))) {
        el.removeAttribute("id");
        for (const name of el.getAttributeNames()) if (name.indexOf("data-rask-") === 0) el.removeAttribute(name);
    }
    copy.setAttribute("data-rask-managed", "");
    copy.setAttribute("aria-hidden", "true");
    copy.setAttribute("inert", "");
    copy.setAttribute("data-activation-direction", direction);
    copy.style.cssText = "position:absolute;top:0;left:0;transition:none";

    quietly = true;
    try {
        for (const el of [last, from.popup]) {
            own(el, "style");
            el.style.transition = "none";
        }
        size(last, from.popup, null, null);
        setShown(last, false);
        own(to.content, "data-activation-direction");
        to.content.setAttribute("data-activation-direction", direction);
        own(next, "style");
        own(to.popup, "style");
        next.style.transition = to.popup.style.transition = "none";
        setShown(next, true);
    } finally {
        quietly = false;
    }
    void last.offsetHeight;
    last.style.transition = from.popup.style.transition = "";
    const [wide, tall] = [to.popup.offsetWidth, to.popup.offsetHeight];
    const is = next.getBoundingClientRect();
    const glide = (glides.get(next) || 0) + 1;
    glides.set(next, glide);
    const place = {left: next.style.left, top: next.style.top};
    next.style.left = was.left + "px";
    next.style.top = was.top + "px";
    size(next, to.popup, width, height);
    to.viewport.append(copy);
    void next.offsetHeight;
    next.style.transition = to.popup.style.transition = copy.style.transition = "";
    copy.setAttribute("data-ending-style", "");
    next.style.left = is.left + "px";
    next.style.top = is.top + "px";
    size(next, to.popup, wide, tall);
    settled(copy, function () { copy.remove(); });
    settled(to.popup, function () {
        if (glides.get(next) !== glide) return; // on its way again
        size(next, to.popup, null, null);
        next.style.transition = "none";
        next.style.left = place.left;
        next.style.top = place.top;
        void next.offsetHeight;
        next.style.transition = "";
    });
}

// ----- The pointer ------------------------------------------------------------------------------------------------

function waitsFor(ms: number, then: () => void): void {
    window.clearTimeout(waits);
    waits = window.setTimeout(then, ms);
}

function isInside(area: Point[], at: Point): boolean {
    let inside = false;
    for (let i = 0, j = area.length - 1; i < area.length; j = i++) {
        const [a, b] = [area[i], area[j]];
        if (a.y > at.y !== b.y > at.y && at.x < (b.x - a.x) * (at.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
    }
    return inside;
}

function closes(menu: Element): void {
    const panel = openIn(menu);
    way = null;
    if (panel) setShown(panel, false);
}

/** What the pointer rests on: a trigger opens its panel, a panel stays, and anything else closes it. */
function over(target: EventTarget | null): void {
    const trigger = near(target, TRIGGER) as HTMLElement | null;
    const menu = near(target, MENU);
    if (near(target, PANEL)) {
        window.clearTimeout(waits);
        way = null;
        return;
    }
    if (trigger && menu) {
        way = null;
        const open = openIn(menu);
        if (open && open.id === trigger.getAttribute("popovertarget")) {
            window.clearTimeout(waits);
        } else if (open) {
            window.clearTimeout(waits);
            shows(trigger, "pointer");
        } else {
            waitsFor(RESTS, function () { shows(trigger, "pointer"); });
        }
        return;
    }
    document.querySelectorAll(MENU).forEach(function (one) {
        // One the reader pressed open stays until it is pressed away.
        if (openIn(one) && hovered) waitsFor(AWAY, function () { closes(one); });
    });
    if (!hovered) window.clearTimeout(waits);
}

listen("pointerover", function (e) {
    if (e.pointerType === "touch") return;
    if (way && isInside(way, {x: e.clientX, y: e.clientY})) return;
    over(e.target);
}, {capture: true, passive: true});

listen("pointerout", function (e) {
    const trigger = near(e.target, TRIGGER);
    const panel = trigger && panelOf(trigger);
    if (e.pointerType === "touch" || !trigger || !panel || !isShown(panel) || (e.relatedTarget instanceof Node && trigger.contains(e.relatedTarget))) return;
    const box = panel.getBoundingClientRect();
    const at = {x: e.clientX, y: e.clientY};
    if (box.top >= trigger.getBoundingClientRect().bottom) {
        way = [{x: at.x - 1, y: at.y - 1}, {x: at.x + 1, y: at.y - 1}, {x: box.right, y: box.top + 1}, {x: box.left, y: box.top + 1}];
    }
}, {capture: true, passive: true});

listen("pointermove", function (e) {
    if (!way) return;
    const {target} = e;
    if (!isInside(way, {x: e.clientX, y: e.clientY})) {
        way = null;
        over(target);
        return;
    }
    // On the way, and stopping there: then it is what it stands on that is meant.
    waitsFor(100, function () {
        way = null;
        over(target);
    });
}, {capture: true, passive: true});

listen("click", function (e) {
    const trigger = near(e.target, TRIGGER);
    const panel = trigger && panelOf(trigger);
    if (!trigger || !panel) return;
    window.clearTimeout(waits);
    const menu = trigger.closest(MENU);
    if (isShown(panel) && hovered && Date.now() - hovered < PATIENT) {
        e.preventDefault(); // the pointer opened it a moment ago: the press means the same
        hovered = 0;
        return;
    }
    hovered = 0;
    if (!isShown(panel) && menu && openIn(menu)) {
        e.preventDefault();
        shows(trigger as HTMLElement, "key");
    }
}, true);

// ----- The keyboard: one stop of the Tab key for the row, one for a panel ----------------------------------------------

function stopsOf(row: Element): HTMLElement[] {
    const isRow = row.matches(MENU);
    return Array.from(row.querySelectorAll<HTMLElement>(isRow ? TRIGGER + ",[data-slot=navigation-menu-link]" : STOPS)).filter(function (one) {
        return one.closest(CONTENT + "," + MENU) === row && !(one as HTMLButtonElement).disabled && one.checkVisibility();
    });
}

function rove(row: Element, at?: HTMLElement): void {
    const all = stopsOf(row);
    const one = at || all.find(function (each) { return each.tabIndex === 0 && each.hasAttribute("tabindex"); }) || all[0];
    for (const each of all) {
        own(each, "tabindex");
        const says = each === one ? "0" : "-1";
        if (each.getAttribute("tabindex") !== says) each.setAttribute("tabindex", says);
    }
}

listen("keydown", function (e) {
    const row = near(e.target, CONTENT + "," + MENU);
    const target = e.target;
    if (!row || !near(row, MENU) || !(target instanceof HTMLElement) || e.defaultPrevented || e.ctrlKey || e.altKey || e.metaKey || target.matches("input,select,textarea")) return;
    const isRow = row.matches(MENU);
    if (isRow && e.key === "ArrowDown" && target.matches(TRIGGER)) {
        e.preventDefault();
        hovered = 0;
        shows(target, "key");
        return;
    }
    const turns = getComputedStyle(row).direction === "rtl" ? -1 : 1;
    const by = e.key === "ArrowRight" ? turns : e.key === "ArrowLeft" ? -turns : isRow ? 0 : e.key === "ArrowDown" ? 1 : e.key === "ArrowUp" ? -1 : 0;
    if (!by) return;
    const all = stopsOf(row);
    const next = all[all.indexOf(target) + by];
    e.preventDefault();
    if (next) next.focus();
}, true);

// Escape closes it, the browser's own; whoever was in it, or nowhere, is on its trigger then.
listen("keydown", function (e) {
    if (e.key !== "Escape") return;
    document.querySelectorAll(MENU).forEach(function (menu) {
        const panel = openIn(menu);
        const active = document.activeElement;
        if (panel && (!active || active === document.body || panel.contains(active))) triggerOf(panel)?.focus({preventScroll: true});
    });
}, true);

listen("focusin", function (e) {
    const row = near(e.target, CONTENT + "," + MENU);
    if (row && near(row, MENU) && stopsOf(row).indexOf(e.target as HTMLElement) >= 0) rove(row, e.target as HTMLElement);
}, true);

// ----- What comes and goes ----------------------------------------------------------------------------------------------

listen("beforetoggle", function (e) {
    const panel = e.target;
    if (!(panel instanceof HTMLElement) || !panel.matches(PANEL) || quietly) return;
    // One that opens by itself, or goes for good, slides nowhere.
    const inside = parts(panel);
    if (inside) {
        own(inside.content, "data-activation-direction");
        inside.content.removeAttribute("data-activation-direction");
    }
}, true);

listen("toggle", function (e) {
    const panel = e.target;
    if (!(panel instanceof HTMLElement) || !panel.matches(PANEL)) return;
    const inside = parts(panel);
    if (isShown(panel) && inside) rove(inside.content);
}, true);

new MutationObserver(function (records) {
    for (const record of records) {
        record.addedNodes.forEach(function (added) {
            if (added instanceof Element && (added.matches(MENU) || added.querySelector(MENU))) every();
        });
    }
}).observe(document.documentElement, {subtree: true, childList: true});

function every(): void {
    document.querySelectorAll(MENU).forEach(function (menu) { rove(menu); });
}

every();
