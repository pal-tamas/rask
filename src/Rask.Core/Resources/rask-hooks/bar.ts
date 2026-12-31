// A row of buttons that is one stop of the Tab key (data-rask-bar), and a bar of menus.
//
// A toolbar of toggles and the menus along the top of a window are walked by the arrows: Tab comes in at the button the
// reader was on last and goes out again. The page says which button is the stop as it renders (`tabindex`); from the
// first arrow on it is the browser's, held against the next render.
//
//   data-rask-bar="horizontal" | "vertical"   on the element around the buttons; the arrows across it do nothing
//   data-rask-bar-item                        on each button. A disabled one is stepped over. The ends meet.
//
// A BAR OF MENUS is one whose buttons open popovers (`popovertarget`). While one of its menus is open the others are one
// move away: the pointer over another button opens that one, and the left and right arrows inside a menu go on to the
// next, unless the row they are on opens a menu of its own or they are inside one.

import {isShown, listen, near, own, page, setShown} from "../rask-owned.js";

const BAR = "[data-rask-bar]";
const ITEM = "[data-rask-bar-item]";

function itemsOf(bar: Element): HTMLElement[] {
    return Array.prototype.filter.call(bar.querySelectorAll(ITEM), function (item: Element) {
        return item.closest(BAR) === bar && !item.matches(":disabled,[aria-disabled=true],[data-disabled]");
    }) as HTMLElement[];
}

function menuOf(item: Element): HTMLElement | null {
    const id = item.getAttribute("popovertarget");
    return id ? page!.getElementById(id) : null;
}

/** The place `by` steps from `at` among `count`, round the ends. */
export function around(at: number, by: number, count: number): number {
    return count === 0 ? -1 : (((at + by) % count) + count) % count;
}

/** Which way `key` goes along a bar: the step, or null for a key that is not the bar's. */
export function along(key: string, vertical: boolean, rtl: boolean): number | null {
    if (vertical) {
        return key === "ArrowDown" ? 1 : key === "ArrowUp" ? -1 : null;
    }
    const step = key === "ArrowRight" ? 1 : key === "ArrowLeft" ? -1 : null;
    return step === null ? null : rtl ? -step : step;
}

function stop(bar: Element, item: HTMLElement): void {
    bar.querySelectorAll<HTMLElement>(ITEM).forEach(function (each) {
        own(each, "tabindex");
        each.tabIndex = each === item ? 0 : -1;
    });
}

function go(bar: Element, item: HTMLElement): void {
    stop(bar, item);
    item.focus();
}

function openIn(bar: Element): HTMLElement | null {
    return itemsOf(bar).filter(function (item) { return isShown(menuOf(item)); })[0] || null;
}

function turn(from: HTMLElement, to: HTMLElement): void {
    if (from !== to) {
        setShown(menuOf(from), false);
        to.focus({preventScroll: true}); // where Escape hands the focus back to
        setShown(menuOf(to), true);
    }
}

function rtl(el: Element): boolean {
    return getComputedStyle(el).direction === "rtl";
}

// Whether the arrow is a submenu's: into one from the row that opens it, or out of the one the reader is in.
function inSubmenu(menu: Element, forward: boolean): boolean {
    const lit = menu.querySelectorAll("[data-active]");
    const row = lit[lit.length - 1];
    return forward ? !!row && row.getAttribute("aria-haspopup") === "menu" : !!row && row.closest("[role=menu]") !== menu;
}

if (page) {
    listen("keydown", function (e) {
        const target = e.target;
        const bar = near(target, BAR);
        if (!bar || e.ctrlKey || e.altKey || e.metaKey || !(target instanceof Element)) {
            return;
        }
        const step = along(e.key, bar.getAttribute("data-rask-bar") === "vertical", rtl(bar));
        const items = itemsOf(bar);
        const item = target.closest<HTMLElement>(ITEM);
        if (item && item.closest(BAR) === bar) {
            const to = step !== null ? items[around(items.indexOf(item), step, items.length)]
                : e.key === "Home" ? items[0] : e.key === "End" ? items[items.length - 1] : null;
            if (to) {
                e.preventDefault();
                const open = openIn(bar);
                go(bar, to);
                if (open) {
                    turn(open, to);
                }
            }
            return;
        }
        const open = step === null ? null : openIn(bar);
        const menu = open && menuOf(open);
        if (open && menu && menu.contains(target) && !inSubmenu(menu, step === 1)) {
            e.preventDefault();
            const to = items[around(items.indexOf(open), step!, items.length)];
            stop(bar, to);
            turn(open, to);
        }
    }, true);

    listen("pointerover", function (e) {
        const item = e.pointerType === "touch" ? null : near(e.target, ITEM);
        const bar = item && item.closest(BAR);
        const open = bar && menuOf(item!) ? openIn(bar) : null;
        if (open && open !== item) {
            stop(bar!, item!);
            turn(open, item!);
        }
    }, {capture: true, passive: true});

    // Tab comes back to the button the reader pressed.
    listen("focusin", function (e) {
        const item = near(e.target, ITEM);
        const bar = item && item.closest(BAR);
        if (bar) {
            stop(bar, item!);
        }
    }, true);
}
