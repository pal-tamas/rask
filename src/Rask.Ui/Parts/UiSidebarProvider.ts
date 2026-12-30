// The sidebar in the browser: opening and closing it, the shortcut, what this browser remembers, and the sheet it is on a phone.
//
// THE PROVIDER'S BOX says `data-sidebar-state="<turn> expanded|collapsed"`, the page's word. A new turn is the page opening or
// closing it itself; the same turn is the answer to a press, which may come late and is passed over (BrowserState.cs). Its hidden
// field tells the page what the reader did.
//
// EACH SIDEBAR's `data-state` and `data-collapsible` are what shadcn's classes read. They are held against the page's renders
// (the runtime's seam, rask-owned.ts), so one drawn meanwhile leaves the sidebar as the reader has it.
//
// ON A PHONE the same box is a popover over the page: Escape and a press outside close it, and so does following a link in it
// (rask-close-on-navigate.ts). The page behind it is inert meanwhile, which makes it the dialog it says it is.

const BOX = "[data-slot=sidebar-wrapper]";
const SAID = "data-sidebar-state";
const FRAME = "[data-slot=sidebar][data-collapses]";
const COOKIE = "sidebar_state";
const WEEK = 60 * 60 * 24 * 7;

// Tailwind's `md`, from the other side.
const phone = matchMedia("(width < 48rem)");

const isOpen = new WeakMap<Element, boolean>();
const told = new WeakMap<Element, string[]>();

interface Seam { owned: WeakMap<Element, Set<string>>; }

function hold(el: Element, name: string, value: string | null): void {
    const seam = (globalThis as unknown as {__raskHookSeam?: Seam}).__raskHookSeam;
    if (seam) {
        const names = seam.owned.get(el) || new Set<string>();
        names.add(name);
        seam.owned.set(el, names);
    }
    if (value === null) el.removeAttribute(name); else el.setAttribute(name, value);
}

function letGo(el: Element, name: string): void {
    const seam = (globalThis as unknown as {__raskHookSeam?: Seam}).__raskHookSeam;
    seam?.owned.get(el)?.delete(name);
    el.removeAttribute(name);
}

function word(said: string | null): [string, string] {
    const at = (said || "").indexOf(" ");
    return [(said || "").slice(0, at), (said || "").slice(at + 1)];
}

function open(box: Element): boolean {
    return isOpen.get(box) ?? word(box.getAttribute(SAID))[1] !== "collapsed";
}

function framesOf(box: Element): HTMLElement[] {
    return [...box.querySelectorAll<HTMLElement>(FRAME)].filter(frame => frame.closest(BOX) === box);
}

function panelOf(frame: Element): HTMLElement | null {
    return frame.querySelector<HTMLElement>(":scope > [data-slot=sidebar-container]");
}

function draw(box: Element): void {
    const wide = open(box);
    for (const frame of framesOf(box)) {
        hold(frame, "data-state", wide ? "expanded" : "collapsed");
        // The sheet of a phone always shows its words.
        hold(frame, "data-collapsible", wide || phone.matches ? "" : frame.getAttribute("data-collapses"));
    }
}

function turn(box: Element, wide: boolean): void {
    isOpen.set(box, wide);
    draw(box);
    const secure = location.protocol === "https:" ? "; Secure" : "";
    document.cookie = `${COOKIE}=${wide}; path=/; max-age=${WEEK}; SameSite=Lax${secure}`;
    tell(box, wide);
}

function tell(box: Element, wide: boolean): void {
    const field = box.querySelector<HTMLInputElement>(":scope > input[data-sidebar=state]");
    if (!field) return;
    field.value = wide ? "expanded" : "collapsed";
    const waits = told.get(box);
    if (waits) waits.push(field.value); else told.set(box, [field.value]);
    field.dispatchEvent(new Event("input", {bubbles: true}));
    field.dispatchEvent(new Event("change", {bubbles: true}));
}

function press(box: Element): void {
    if (!phone.matches) {
        turn(box, !open(box));
        return;
    }
    const panel = framesOf(box).map(panelOf).find(one => one !== null);
    if (!panel) return;
    if (panel.matches(":popover-open")) {
        panel.hidePopover();
        return;
    }
    draw(box);
    hold(panel, "role", "dialog");
    hold(panel, "aria-modal", "true");
    hold(panel, "aria-label", panel.getAttribute("data-sidebar-name"));
    hold(panel, "tabindex", "-1");
    hold(panel, "autofocus", ""); // the browser puts the focus here as it shows it
    panel.showPopover();
    // After it, not before: what is inert has lost the focus, and the browser would have nothing to give it back to.
    shade(panel);
}

// Everything beside the panel and beside what holds it, up to the page itself.
let behind: Element[] = [];

function shade(panel: Element): void {
    for (let at: Element | null = panel; at && at !== document.body; at = at.parentElement) {
        for (const other of at.parentElement?.children ?? []) {
            if (other !== at && !other.hasAttribute("inert") && !(other instanceof HTMLScriptElement)) {
                hold(other, "inert", "");
                behind.push(other);
            }
        }
    }
}

function unshade(): void {
    for (const other of behind) letGo(other, "inert");
    behind = [];
}

document.addEventListener("click", e => {
    const button = e.target instanceof Element ? e.target.closest("[data-sidebar=trigger],[data-sidebar=rail]") : null;
    const box = button?.closest(BOX);
    if (box && !button!.matches(":disabled")) press(box);
});

document.addEventListener("keydown", e => {
    if (e.key !== "b" || !(e.metaKey || e.ctrlKey) || e.altKey || e.defaultPrevented) return;
    const boxes = document.querySelectorAll(BOX);
    if (boxes.length === 0) return;
    e.preventDefault();
    boxes.forEach(press);
});

// The page can be used again before the sheet is hidden: the browser gives the focus back to the trigger, which must not be inert
// by then. The sheet is no dialog after it is: it has the focus until then, and must be able to.
function closing(type: string, undo: (panel: HTMLElement) => void): void {
    document.addEventListener(type, e => {
        const panel = e.target;
        if (panel instanceof HTMLElement && panel.matches("[data-slot=sidebar-container]") && (e as ToggleEvent).newState === "closed") undo(panel);
    }, true);
}

closing("beforetoggle", unshade);
closing("toggle", panel => {
    for (const name of ["role", "aria-modal", "aria-label", "tabindex", "autofocus"]) letGo(panel, name);
});

phone.addEventListener("change", () => {
    document.querySelectorAll(BOX).forEach(box => {
        for (const frame of framesOf(box)) {
            const panel = panelOf(frame);
            if (panel?.matches(":popover-open")) panel.hidePopover();
        }
        draw(box);
    });
});

new MutationObserver(records => {
    for (const record of records) {
        const box = record.target as Element;
        const [turnNow, said] = word(box.getAttribute(SAID));
        const waits = told.get(box) || [];
        const echo = turnNow === word(record.oldValue)[0] ? waits.indexOf(said) : -1;
        if (echo >= 0) {
            waits.splice(0, echo + 1);
        } else {
            waits.length = 0;
            isOpen.set(box, said !== "collapsed");
            draw(box);
        }
    }
}).observe(document.documentElement, {subtree: true, attributes: true, attributeOldValue: true, attributeFilter: [SAID]});

// A page drawn where the cookie was not seen, by an app that runs in the browser, takes what this browser remembers.
function remember(): void {
    const kept = document.cookie.split("; ").find(one => one.startsWith(COOKIE + "="))?.slice(COOKIE.length + 1);
    document.querySelectorAll(BOX).forEach(box => {
        if (kept && box.hasAttribute("data-sidebar-remembered") && open(box) !== (kept === "true")) {
            isOpen.set(box, kept === "true");
            draw(box);
            tell(box, kept === "true");
        } else if (phone.matches) {
            draw(box);
        }
    });
}

if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", remember); else remember();
