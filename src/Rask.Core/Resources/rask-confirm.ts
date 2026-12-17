// Asking before an action, the same on both hosts: Livewire's `wire:confirm`, written by `.Confirm("…")`.
//
// `data-rask-confirm` holds the question, shown in the browser's own confirm(). With `data-rask-confirm-expect`
// beside it (`.Confirm("…", expect: name)`, Livewire's `.prompt`) the reader types the answer into prompt(), and
// the action goes only on an exact match. Asked by the hosts' click and submit listeners before anything is sent,
// so a cancelled action sends nothing — not the event, and not the fields waiting to go ahead of it.
//
// With Ui.Confirm in the layout the question is asked in that dialog instead (rask-confirm-dialog.ts, through the
// seam). It answers later, so the action is refused now and a yes makes it again: the same press, or the same
// submit by the same button, which is then let through.
//
// The page can render again while the reader is asked — a poll, a board told of every change, a sheet drawn anew —
// as often as it likes, and the pressed control is by then drawn from a newer page, its handler a new closure, its
// id perhaps another: an event read from the page the question was asked on is long past what the host remembers.
// So a yes presses the SAME button again, as a fresh press of the page as it is now: the element pressed while it is
// still on the page as that button (its key path, its question: a render may have made the node another control), or
// the one drawn under its key path in its place. What stands there asking something else, or nothing, is another
// action, and nothing runs. A button that left the page with nothing in its place is looked for by the pressed
// handler's id, its event read from the page the question was asked on, so the host runs the handler the reader said
// yes to, or nothing (Component.StaleEvents.cs).
//
// The press goes once the page has caught up (onceCaughtUp): on the server, once every page the host sent before
// the yes is on screen, which the host says by answering a question behind them all; a slow line can keep them on
// the way for as long as it likes, and a press read from the page the question was asked on, ten renders behind the
// host's, runs nothing. A yes in the browser's own confirm() is a press made again too: that dialog holds the page
// still while the host renders on, so the press it held is long stale by the answer and is never sent.

import {currentPage, readFrom} from "./rask-batch.js";
import {busy} from "./rask-busy.js";
import {seam} from "./rask-owned.js";

const HANDLER = "data-rask-on-click";
const QUESTION = "data-rask-confirm";
const EXPECT = "data-rask-confirm-expect";
const KEY = "data-rask-key";

// The element a yes is pressing again, while it is: it was asked already, as the element it stands for.
let pressing: Element | null = null;

/**
 * Whether the action `el` is about to send may go: true when it asks nothing. `again` makes the action a second time,
 * for a yes given after this has returned — a press on the same button unless given: in Ui.Confirm, and for a press
 * in the browser's own dialog, which may have held the page while it was drawn anew.
 */
export function confirmed(el: Element | null, again?: () => void): boolean {
    if (!el || el === pressing) return true;
    const question = el.getAttribute(QUESTION);
    if (question === null) return true;
    const expect = el.getAttribute(EXPECT);
    const make = again || pressAgain(el);
    const inDialog = seam.confirm ? seam.confirm(el, question, expect, make) : null;
    if (inDialog !== null) return inDialog;
    const yes = expect === null ? window.confirm(question) : window.prompt(question) === expect;
    if (!yes || again) return yes;
    make();
    return false;
}

// How the host says the page holds every page it sent: `then` runs once they are on screen. The server's runtime
// asks the server (rask.ts); the browser's renders in the page, and its pages are timed instead.
let caughtUpBy: ((then: () => void) => void) | null = null;

/** Lets the host say when the page holds every page it sent before `then` was handed in, and runs `then` then. */
export function pagesCaughtUpBy(ask: (then: () => void) => void): void {
    caughtUpBy = ask;
}

// When a press made again goes on a page rendered in the browser, in ms: a page with no other after it for QUIET is
// the page as it is; a press waits at most WINDOW for a page to land when none is on its way, and at most MOST on a
// page that never stops.
const QUIET = 50;
const WINDOW = 300;
const MOST = 1500;
const LOOK = 16;

// Runs `make` once the page has caught up. A page rendering live has its next one on the way at any moment, and a
// press read from a page older than the two before the host's is not one the host can show is the same: a handler
// that is a new closure in every render (a row read anew), and nothing runs. After the browser's own dialog let go,
// what the host sent while it was open is still on the way, for as long as the line takes: the server answers a
// question behind it all, and the press goes once that answer is on screen. Rendered in the browser, the press waits
// for a page to land and goes just after it, the furthest from the next — or, when none lands, at the end of the
// window.
// The page is busy while the press waits (rask-busy.ts): the press itself takes its own hold as it is made, before
// this one lets go.
function onceCaughtUp(press: () => void): void {
    const release = busy();
    const make = function (): void {
        try {
            press();
        } finally {
            release();
        }
    };
    if (caughtUpBy) {
        caughtUpBy(make);
        return;
    }
    const start = performance.now();
    let seen = currentPage();
    let landed = -1;
    const look = function (): void {
        const at = performance.now();
        if (currentPage() !== seen) {
            seen = currentPage();
            landed = at;
        }
        const ready = landed >= 0 ? at - landed >= QUIET : at - start >= WINDOW;
        if (ready || at - start >= MOST) make();
        else setTimeout(look, LOOK);
    };
    setTimeout(look, LOOK);
}

// The press on `el` made again as the page stands at the answer: a fresh press of the same button, or — once `el` has
// left the page with nothing under its key path asking the same — of the element carrying its handler's id, read
// from the page it was asked on, which the host runs only when it can show its handler is the one pressed.
function pressAgain(el: Element): () => void {
    const asked = ask(el);
    const keys = keyPath(el);
    const id = el.getAttribute(HANDLER);
    const page = currentPage();
    return function (): void {
        onceCaughtUp(function (): void {
            const same = sameButton(el, keys, asked, id !== null);
            if (same) {
                press(same);
                return;
            }
            const now = !el.isConnected && id !== null ? carrying(el, id) : null;
            if (now) readFrom(page, function () { press(now); });
        });
    };
}

function press(el: HTMLElement): void {
    pressing = el;
    try {
        el.click();
    } finally {
        pressing = null;
    }
}

// What `el` asks, whole: the question and the answer it expects.
function ask(el: Element): string {
    return el.getAttribute(QUESTION) + "\n" + el.getAttribute(EXPECT);
}

// The keys from the document down to `el`, its own last: null when `el` has no key of its own.
function keyPath(el: Element): string | null {
    if (el.getAttribute(KEY) === null) return null;
    const keys: string[] = [];
    for (let at: Element | null = el; at; at = at.parentElement) {
        const key = at.getAttribute(KEY);
        if (key !== null) keys.push(key);
    }
    return JSON.stringify(keys);
}

// The button the reader pressed, on the page as it is now: `el` itself while it is still on it, or the one drawn
// under the same key path in its place — while it is a control of the same kind that asks the same question.
function sameButton(el: Element, keys: string | null, asked: string, handled: boolean): HTMLElement | null {
    if (asks(el, keys, asked, handled)) return el as HTMLElement;
    if (keys === null) return null;
    let found: HTMLElement | null = null;
    const all = el.ownerDocument.querySelectorAll<HTMLElement>("[" + KEY + "]");
    for (let i = 0; i < all.length; i++) {
        if (keyPath(all[i]) !== keys || !pressable(all[i], el, asked, handled)) continue;
        if (found) return null;
        found = all[i];
    }
    return found;
}

// Whether `el` is still on the page as the control that was pressed. A render can keep the element and make it another
// control — the morph hands a node it no longer needs where it was to the next one it draws — so being on the page is
// not enough: it has to keep its key path, ask the same, and carry a handler as it did. One that does not is looked for
// under its key path, as one that left; one still on the page, made another control, is never pressed by its id.
function asks(el: Element, keys: string | null, asked: string, handled: boolean): boolean {
    return el.isConnected && keyPath(el) === keys && pressable(el, el, asked, handled) !== null;
}

function pressable(now: Element, was: Element, asked: string, handled: boolean): HTMLElement | null {
    return now.tagName === was.tagName && (now.getAttribute(HANDLER) !== null) === handled && ask(now) === asked
        ? now as HTMLElement
        : null;
}

// The element carrying handler `id` now: `el` itself while it still does, else the one that took its place.
function carrying(el: Element, id: string): HTMLElement | null {
    if (el.isConnected && el.getAttribute(HANDLER) === id) return el as HTMLElement;
    const all = el.ownerDocument.querySelectorAll<HTMLElement>("[" + HANDLER + "]");
    for (let i = 0; i < all.length; i++) {
        if (all[i].getAttribute(HANDLER) === id) return all[i];
    }
    return null;
}

/** Whether a submit may go: the form asks first, then the button that submitted it. */
export function submitConfirmed(form: Element, submitter: Element | null): boolean {
    const again = function (): void { resubmit(form as HTMLFormElement, submitter); };
    return confirmed(form, again) && confirmed(submitter, again);
}

// The same submit again, by the same button while it is still one that submits this form.
function resubmit(form: HTMLFormElement, submitter: Element | null): void {
    if (!form.isConnected) return;
    try {
        form.requestSubmit(submitter as HTMLElement | null);
    } catch {
        form.requestSubmit();
    }
}
