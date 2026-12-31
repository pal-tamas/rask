// Script fixture for rask-close-on-navigate.ts — what the reader had open over the page closes when the app
// navigates — and for rask-navigated.ts, the signal it shares with rask-persist.ts's drawer.
//
// The hooks listen on the document and wrap `history` as they are imported, so the page they find is made first: a
// document that keeps its listeners, a location the stub history moves, and the overlays of a layout — popovers of
// each kind, a modal dialog and a non-modal one, a drawer's checkbox. Each scenario opens them, navigates, and reads
// what is still open. The C# test (CloseOnNavigateTests) runs this on Jint and asserts what it reports.

import {report} from "../../Rask.TestSupport/ScriptFixtures/fixture.js";
import {advance, installClock} from "./hand-clock.js";

type Heard = (e: unknown) => void;

const heard: Record<string, Heard[]> = {};
const windowHeard: Record<string, Heard[]> = {};

class StubElement {
    readonly attributes: Record<string, string>;
    id = "";

    constructor(attributes: Record<string, string> = {}) {
        this.attributes = attributes;
    }

    hasAttribute(name: string): boolean { return name in this.attributes; }

    getAttribute(name: string): string | null { return name in this.attributes ? this.attributes[name] : null; }

    setAttribute(name: string, value: string): void { this.attributes[name] = value; }

    removeAttribute(name: string): void { delete this.attributes[name]; }

    closest(): StubElement | null { return null; }

    contains(other: unknown): boolean { return other === this; }

    matches(): boolean { return false; }

    querySelector(): null { return null; }

    querySelectorAll(): StubElement[] { return []; }

    dispatchEvent(): boolean { return true; }
}

class StubHTMLElement extends StubElement {
}

// A popover of the kind `popover` says: shown, or not, and how often it was hidden.
class StubPopover extends StubHTMLElement {
    shown = true;
    hides = 0;

    constructor(kind: string) {
        super({popover: kind});
    }

    matches(selector: string): boolean { return selector === ":popover-open" && this.shown; }

    hidePopover(): void {
        this.shown = false;
        this.hides++;
    }
}

// A dialog: open modally (showModal) or not (the `open` attribute), and how often it was closed.
class StubDialog extends StubHTMLElement {
    open = true;
    closes = 0;

    constructor(readonly modal: boolean) {
        super();
    }

    matches(selector: string): boolean { return selector === ":modal" && this.open && this.modal; }

    close(): void {
        this.open = false;
        this.closes++;
    }
}

// The drawer's checkbox (Ui.Sidebar's #sidebar-open).
class StubInput extends StubHTMLElement {
    checked = true;
    changes = 0;

    dispatchEvent(e: {type: string}): boolean {
        if (e.type === "change") this.changes++;
        return true;
    }
}

// A link as the browser resolves one against the page.
class StubAnchor extends StubHTMLElement {
    href: string;
    origin: string;
    pathname: string;
    search: string;
    target = "";

    constructor(href: string) {
        super({href});
        const url = resolve(href);
        this.href = url.origin + url.pathname + url.search + url.hash;
        this.origin = url.origin;
        this.pathname = url.pathname;
        this.search = url.search;
    }

    closest(selector: string): StubElement | null { return selector === "a[href]" ? this : null; }
}

let overlays: StubElement[] = [];

// An address taken apart as the browser would, against this app's origin: no `URL` on the script host.
function resolve(href: string): {origin: string; pathname: string; search: string; hash: string} {
    const absolute = /^(https?:\/\/[^/]+)(.*)$/.exec(href);
    const origin = absolute ? absolute[1] : "https://app.test";
    let rest = absolute ? absolute[2] || "/" : href;
    const hashAt = rest.indexOf("#");
    const hash = hashAt >= 0 ? rest.slice(hashAt) : "";
    if (hashAt >= 0) rest = rest.slice(0, hashAt);
    const queryAt = rest.indexOf("?");
    return {
        origin,
        pathname: queryAt >= 0 ? rest.slice(0, queryAt) : rest,
        search: queryAt >= 0 ? rest.slice(queryAt) : "",
        hash,
    };
}

const location = {origin: "https://app.test", pathname: "/home", search: ""};

function move(url: string): void {
    const to = resolve(url);
    location.pathname = to.pathname;
    location.search = to.search;
}

const page = globalThis as unknown as Record<string, unknown>;
page.window = globalThis;
page.Element = StubElement;
page.HTMLElement = StubHTMLElement;
page.HTMLDialogElement = StubDialog;
page.HTMLInputElement = StubInput;
page.HTMLAnchorElement = StubAnchor;
page.Node = StubElement;
page.Event = class {
    constructor(readonly type: string) {
    }
};
page.location = location;
page.history = {
    pushState(_state: unknown, _title: string, url: string) { move(url); },
    replaceState(_state: unknown, _title: string, url: string) { move(url); },
};
page.addEventListener = (type: string, listener: Heard) => { (windowHeard[type] ||= []).push(listener); };
page.document = {
    documentElement: new StubElement(),
    body: null,
    activeElement: null,
    addEventListener(type: string, listener: Heard) { (heard[type] ||= []).push(listener); },
    querySelectorAll(selector: string) {
        if (selector === "[popover]") return overlays.filter(e => e instanceof StubPopover);
        if (selector === "dialog[open]") return overlays.filter(e => e instanceof StubDialog && e.open);
        if (selector === "[data-rask-uncheck-on-navigate]") return overlays.filter(e => e instanceof StubInput);
        return [];
    },
    getElementById() { return null; },
};
installClock();

await import("../../../src/Rask.Core/Resources/rask-persist.js");
await import("../../../src/Rask.Core/Resources/rask-close-on-navigate.js");
const {openedAs} = await import("../../../src/Rask.Core/Resources/rask-owned.js");

// The layout's overlays, all open: one of each kind.
function layout() {
    const open = {
        menu: new StubPopover("auto"),
        bare: new StubPopover(""),
        hint: new StubPopover("hint"),
        toast: new StubPopover("manual"),
        flyout: new StubDialog(true),
        inline: new StubDialog(false),
        drawer: new StubInput({"data-rask-uncheck-on-navigate": ""}),
    };
    const closed = new StubPopover("auto");
    closed.shown = false;
    overlays = [open.menu, open.bare, open.hint, open.toast, open.flyout, open.inline, open.drawer, closed];

    return {...open, closed};
}

type Layout = ReturnType<typeof layout>;

// What is still open, and what was closed more than once.
function state(open: Layout) {
    return {
        menu: open.menu.shown,
        bare: open.bare.shown,
        hint: open.hint.shown,
        toast: open.toast.shown,
        flyout: open.flyout.open,
        inline: open.inline.open,
        drawer: open.drawer.checked,
        closedHides: open.closed.hides,
    };
}

// A plain press on `link`, as every listener on the document hears it.
function press(link: StubAnchor, modifiers: {ctrlKey?: boolean} = {}): void {
    const event = {target: link, button: 0, metaKey: false, ctrlKey: !!modifiers.ctrlKey, shiftKey: false, altKey: false};
    for (const listener of heard.click || []) listener(event);
}

const history = page.history as {pushState: (s: unknown, t: string, u: string) => void; replaceState: (s: unknown, t: string, u: string) => void};

// ---- A link to another page: pushState to another path ----
let open = layout();
history.pushState({rask: true}, "", "/products?waiting=true");
const pushed = state(open);

// ---- The page set its own query (SetQuery): the same page ----
open = layout();
history.replaceState({rask: true}, "", "/products?waiting=false");
const query = state(open);

// ---- A link that only moves the query (`?edit=5`): the same page ----
open = layout();
history.pushState({rask: true}, "", "/products?edit=5");
const sameQuery = state(open);

// ---- A redirect to another path ----
open = layout();
history.replaceState({rask: true}, "", "/sign-in");
const redirected = state(open);

// ---- Back to another path: popstate ----
open = layout();
move("/products");
for (const listener of windowHeard.popstate || []) listener({cancelBubble: false});
const back = state(open);

// ---- A Back the reader called off (rask-hooks/leave.ts) ----
open = layout();
move("/home");
for (const listener of windowHeard.popstate || []) listener({cancelBubble: true});
const calledOff = state(open);

// ---- A press on a link to the page already shown: after the click has reached the link ----
move("/products");
open = layout();
press(new StubAnchor("/products"));
const pressedAtOnce = state(open);
advance(0);
const pressedAfter = state(open);

// ---- Links that are not that ----
open = layout();
press(new StubAnchor("/products#reviews"));
press(new StubAnchor("https://elsewhere.test/products"));
press(new StubAnchor("/products"), {ctrlKey: true});
press(new StubAnchor("/products?edit=5"));
advance(0);
const otherLinks = state(open);

// ---- The frame made the new page's dialog out of the old page's: the element was open all along, under another id ----
move("/products");
open = layout();
open.flyout.id = "of-products";
openedAs.set(open.flyout as unknown as Element, "of-products");
open.menu.id = "menu-of-products";
for (const listener of heard.toggle || []) listener({target: open.menu, newState: "open"});
open.flyout.id = "of-orders";
open.menu.id = "menu-of-orders";
history.pushState({rask: true}, "", "/orders?edit=new");
const newPages = state(open);
// From there on it is that page's, and goes with it.
history.pushState({rask: true}, "", "/customers");
const nextPage = state(open);

report({newPages, nextPage, pushed, query, sameQuery, redirected, back, calledOff, pressedAtOnce, pressedAfter, otherLinks});
