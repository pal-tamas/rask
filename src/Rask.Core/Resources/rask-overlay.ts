// What a popover and a modal dialog need that neither a render nor the platform gives them.
//
//   * FOCUS. Tab out of an open popover and it stays open behind the page, with focus somewhere it no longer
//     covers; close one by pressing outside and focus is on <body>, so a keyboard user is back at the top of the
//     document. An auto popover therefore closes when focus leaves it for anything but its own invoker, and
//     one that an outside press closed hands focus to the button that opens it. (Escape is the browser's, and
//     it already hands focus back.) The same from the other end: a panel that takes no focus as it opens
//     leaves it on its invoker, and Shift+Tab from there is focus leaving the pair just as surely — measured
//     on Flux UI's popover, which closes.
//   * A DIALOG A RENDER OPENS (data-rask-modal-open). A render can only write attributes, and `open` on a
//     <dialog> shows it non-modally: no top layer, no ::backdrop, no inert page. So the dialog says
//     data-rask-modal-open="true" | "false" and this calls showModal() / close() to match when it changes, and
//     again whenever the page has its answers and the dialog still shows something else (rask-owned.ts,
//     `converges`). A reader who closes it with Escape is not fought while the page has yet to hear of it, nor
//     when nothing tells the page; one it heard and still answers "true" is opened again. Open while the page says
//     closed is closed again however it came about (`sweep`).
//   * HOW A MODAL IS DISMISSED (data-rask-modal). `closedby` covers three of the four combinations of
//     "Escape closes" and "a press outside closes" and is missing from some engines; the fourth — outside
//     yes, Escape no — it cannot say at all. data-rask-modal="any | press | escape | none" says all four.
//   * data-open, on the dialog while it is shown, so a stylesheet can animate it in and lock the page behind
//     it (`html:has(dialog[data-open])`) without knowing how it was opened.
//   * WHERE THE KEYBOARD STANDS AS IT OPENS (data-rask-modal-focus). The browser focuses the first thing that can take
//     focus by script, a box that scrolls or a popup's list among them. This says the first control the Tab key meets,
//     as shadcn's dialog does, a link only where there is nothing else. What says `autofocus` goes before it.
//     A form that arrives after the dialog opened has its first field focused then, as long as the reader has pressed nothing.
//   * A LAZY DIALOG (a field of its own with data-rask-modal-shown). The page sends what it holds only while it is
//     open, so the field says "true" or "false" each time data-open comes or goes, and the page hears it change.
//   * A SWIPE CLOSES NOTHING. A finger that starts outside an open popover and moves on leaves it open; a tap
//     outside closes it, as Flux UI's do (installSwipeKeepsOpen).
//   * INVOKER COMMANDS where the engine has none: command="show-modal | close | request-close" with commandfor.
//
// All of it is delegated to the document; the two observers are filtered to the two attributes.

import {converges, disown, drive, isShown, listen, near, own, page, seam, setShown, stands, sweepSoon, unasked, untold} from "./rask-owned.js";

type Dialog = HTMLDialogElement & { requestClose?: (value?: string) => void; closedBy?: string };

const MODAL = "data-rask-modal";
const MODAL_OPEN = "data-rask-modal-open";
const SHOWN = "data-rask-modal-shown";
const FIRST = "data-rask-modal-focus";
const TABBED = "input,select,textarea,button,[tabindex],a[href]";

// ----- Popover focus ---------------------------------------------------------------------------------

// Whether `el` opens `panel`: its popovertarget, or the trigger a hover root pairs with it.
function invokes(el: Element, panel: Element): boolean {
    const invoker = el.closest("[popovertarget]");
    return !!invoker && invoker.getAttribute("popovertarget") === panel.id;
}

function isAuto(panel: Element): boolean {
    const kind = panel.getAttribute("popover");
    return kind === "" || kind === "auto";
}

// The open panel that the invoker around `target` names, or null.
function invoked(doc: Document, target: EventTarget | null): Element | null {
    const invoker = near(target, "[popovertarget]");
    const panel = invoker ? doc.getElementById(invoker.getAttribute("popovertarget") || "") : null;
    return panel && isShown(panel) ? panel : null;
}

let pressedAt = 0;
let pressed: EventTarget | null = null;
let touched = false;

function installPopoverFocus(doc: Document): void {
    listen("focusout", function (e) {
        const panel = near(e.target, "[popover]") || invoked(doc, e.target);
        const next = e.relatedTarget;
        // No relatedTarget is focus leaving the window, or a press on something that takes none: not a Tab.
        if (!panel || !(next instanceof Element) || !isAuto(panel) || panel.contains(next) || invokes(next, panel)) {
            return;
        }
        setShown(panel, false);
    });

    listen("pointerdown", function (e) {
        pressedAt = Date.now();
        pressed = e.target;
        touched = (e as PointerEvent).pointerType === "touch";
    }, {capture: true, passive: true});

    // A FINGER that opens a popover keeps the focus where it pressed: a text field inside does not take it by its
    // autofocus, which on a phone raises the keyboard over the list. Measured on Flux UI's select and phone pages
    // (2026-10-27): a tap opens a searchable list with focus on its button; a click or a key, in the search field.
    listen("toggle", function (e) {
        const panel = e.target;
        const field = doc.activeElement;
        if (!touched || !(panel instanceof HTMLElement) || (e as ToggleEvent).newState !== "open" || Date.now() - pressedAt > 1000
            || !(field instanceof HTMLInputElement) || !field.hasAttribute("autofocus") || !panel.contains(field)
            || !(pressed instanceof Element) || panel.contains(pressed)) {
            return;
        }
        const opener = pressed.closest<HTMLElement>("button,[tabindex],input,a[href]");
        if (opener) {
            opener.focus({preventScroll: true});
        }
    }, true);

    // `toggle` does not bubble; it is caught on the way down. Only a close that a press outside caused, and
    // only when it left focus nowhere: a panel the pointer merely left, or one the page closed, takes no focus.
    listen("toggle", function (e) {
        const panel = e.target;
        if (!(panel instanceof HTMLElement) || !panel.id || (e as ToggleEvent).newState !== "closed"
            || !panel.hasAttribute("popover") || Date.now() - pressedAt > 1000
            || (pressed instanceof Node && panel.contains(pressed))
            || (doc.activeElement && doc.activeElement !== doc.body)) {
            return;
        }
        const invokers = doc.querySelectorAll<HTMLElement>("[popovertarget]");
        for (let i = 0; i < invokers.length; i++) {
            if (invokers[i].getAttribute("popovertarget") === panel.id) {
                invokers[i].focus({preventScroll: true});
                return;
            }
        }
    }, true);
}

// ----- A swipe closes nothing ---------------------------------------------------------------------------

// How far a finger may move and still be a tap: Chromium's touch slop.
const SLOP = 15;

// An open auto popover — the last in the document, which is the innermost of nested ones — or null.
function topmost(doc: Document): Element | null {
    const open = doc.querySelectorAll("[popover]");
    for (let i = open.length - 1; i >= 0; i--) {
        if (isAuto(open[i]) && isShown(open[i])) {
            return open[i];
        }
    }
    return null;
}

// A finger that comes down outside an open auto popover and moves on is a swipe or a scroll, and Flux UI's popovers,
// dropdowns and menus stay open under one: they close on a CLICK outside, which a swipe never makes (measured on its
// popover page, 2026-11-04, #1260). The browser's light dismiss closes an auto popover on the pointerup instead, and
// where the page cannot scroll (an overlay's lock) the finger lifts with a pointerup rather than a pointercancel —
// so a swipe across the locked page closed the kit's. Once the finger has moved past a tap's slop, the popover takes
// its pointer (setPointerCapture): the pointerup then lands inside it, and light dismiss has nothing to close. A tap
// outside, a mouse press outside and a real scroll (the browser cancels the pointer) are untouched.
function installSwipeKeepsOpen(doc: Document): void {
    let finger = -1;
    let fromX = 0;
    let fromY = 0;
    listen("pointerdown", function (e) {
        const p = e as PointerEvent;
        const panel = p.pointerType === "mouse" ? null : topmost(doc);
        finger = panel && !(p.target instanceof Node && panel.contains(p.target)) ? p.pointerId : -1;
        fromX = p.clientX;
        fromY = p.clientY;
    }, {capture: true, passive: true});
    listen("pointermove", function (e) {
        const p = e as PointerEvent;
        if (p.pointerId !== finger || Math.abs(p.clientX - fromX) + Math.abs(p.clientY - fromY) <= SLOP) {
            return;
        }
        finger = -1;
        const panel = topmost(doc);
        if (panel) {
            try {
                panel.setPointerCapture(p.pointerId);
            } catch (err) {
                // the pointer is gone already: nothing to hold
            }
        }
    }, {capture: true, passive: true});
    const done = function (e: Event): void {
        if ((e as PointerEvent).pointerId === finger) {
            finger = -1;
        }
    };
    listen("pointerup", done, {capture: true, passive: true});
    listen("pointercancel", done, {capture: true, passive: true});
}

// ----- Modal dialogs ---------------------------------------------------------------------------------

// When each dialog that asked was last opened, to tell which of several open modals is on top (`requested`).
const openedAt = new WeakMap<Element, number>();
let opens = 0;

// Only on a dialog that asked: one carrying either attribute. Any other dialog on the page is left as it is.
function mark(dialog: Element, open: boolean): void {
    if (open && (dialog.hasAttribute(MODAL) || dialog.hasAttribute(MODAL_OPEN))) {
        const was = dialog.hasAttribute("data-open");
        own(dialog, "data-open");
        dialog.setAttribute("data-open", "");
        if (!was) {
            openedAt.set(dialog, ++opens);
            focusFirst(dialog);
            report(dialog, true);
        }
    } else if (!open && dialog.hasAttribute("data-open")) {
        dialog.removeAttribute("data-open");
        disown(dialog, "data-open");
        report(dialog, false);
    }
}

function isTabbed(el: Element): el is HTMLElement {
    return el instanceof HTMLElement && el.tabIndex >= 0 && !el.matches(":disabled,[inert] *") && el.getClientRects().length > 0;
}

// The dialog whose form may still be on its way, and what was focused in it meanwhile: a window over a query opens with grey bars, and
// the only control in it is its cross. Its first field takes the focus as it arrives, unless the reader has done anything by then.
let waiting: {dialog: Element; at: Element | null} | null = null;

function firstIn(dialog: Element): HTMLElement | undefined {
    const all = Array.from(dialog.querySelectorAll(TABBED)).filter(isTabbed);
    return all.find(function (el) { return !el.matches("a"); }) || all[0];
}

function give(dialog: Element, first: HTMLElement | undefined): void {
    waiting = first && first.matches("input,select,textarea") ? null : {dialog, at: first || null};
    if (first) {
        unasked(function () { first.focus(); });
    }
}

function focusFirst(dialog: Element): void {
    const at = dialog.ownerDocument.activeElement;
    waiting = null;
    if (!dialog.hasAttribute(FIRST) || (at && at !== dialog && dialog.contains(at) && isTabbed(at) && !at.matches("a"))) {
        return;
    }
    give(dialog, firstIn(dialog));
}

// Something was drawn: into the dialog that waits, perhaps its first field.
function arrived(doc: Document): void {
    if (!waiting) {
        return;
    }
    const {dialog, at} = waiting;
    const now = doc.activeElement;
    // Shut, or the focus is somewhere it was put since: on a field that asked for it, in another dialog.
    if (!dialog.hasAttribute("data-open") || !dialog.isConnected
        || (now && now !== at && now !== doc.body && (!dialog.contains(now) || isTabbed(now)))) {
        waiting = null;
        return;
    }
    const first = firstIn(dialog);
    if (first && first !== at) {
        give(dialog, first);
    }
}

// A lazy dialog's own field: the page hears it opened or closed, and sends what it holds or takes it away.
function report(dialog: Element, open: boolean): void {
    const field = dialog.querySelector(":scope > input[" + SHOWN + "]");
    const value = open ? "true" : "false";
    if (field instanceof HTMLInputElement && field.value !== value) {
        field.value = value;
        field.dispatchEvent(new Event("change", {bubbles: true}));
    }
}

function showModal(dialog: Dialog): void {
    try {
        if (dialog.open && !dialog.matches(":modal")) {
            dialog.close(); // a render wrote `open`: shown, but not modal
        }
        if (!dialog.open) {
            dialog.showModal();
            if (dialog.open) {
                seam.focusOpened?.(dialog); // a field the same frame brought into it (rask-autofocus.ts)
            }
        }
        mark(dialog, dialog.open);
    } catch (e) {
        // not connected, or it is an open popover
    }
}

function close(dialog: Dialog): void {
    try {
        if (dialog.open) {
            dialog.close();
        }
    } catch (e) {
        // the browser would not close it now: the next sweep tries again (rask-owned.ts, `converges`)
    }
    mark(dialog, dialog.open);
}

// Closes the way the reader asked: a cancel the page may refuse, then the close. Flux's modal fires `cancel`
// for a press outside as it does for Escape, so one listener hears both.
function dismiss(dialog: Dialog): void {
    if (dialog.dispatchEvent(new Event("cancel", {cancelable: true}))) {
        close(dialog);
    }
}

const opened = new WeakSet<Element>();

function reconcile(el: Element): void {
    // The reader's own close of it comes first: a render older than that is not carried out (rask-owned.ts).
    if (!(el instanceof HTMLDialogElement) || stands(el, reconcile)) {
        return;
    }
    const want = el.getAttribute(MODAL_OPEN);
    if (want === "true") {
        opened.add(el);
        drive(el, function () { showModal(el); });
    } else if (opened.has(el) || (want === "false" && el.open)) {
        // "false", or the render stopped saying anything: either way it no longer wants it open. Open while the page
        // says "false" is open against the server's word however it came about — a "true" this hook never saw
        // carried out, or a dialog shown again some other way.
        opened.delete(el);
        drive(el, function () { close(el); });
    }
}

// Whether a dialog shows what its page last said: open and modal for "true", closed for anything else.
function matches(dialog: HTMLDialogElement): boolean {
    return dialog.getAttribute(MODAL_OPEN) === "true" ? dialog.open && dialog.matches(":modal") : !dialog.open;
}

// The page's last word on every dialog it opens and closes, carried out again (rask-owned.ts, `converges`): a
// dialog that already matches is left as it is, and one the reader closed without the page hearing stays closed.
//
// One OPEN against the page's word is closed however it came about, heard or not. Nothing in the page opens a
// dialog the page opens and closes itself, so it is a script's showModal(), or an open the browser kept while a
// close was lost, and it is not the reader's to keep: a modal makes the rest of the page inert, and its buttons
// act on state the server has already let go of (forced open after the server closed it, it
// stayed open through a press and the render that answered it). The next sweep closes it: a frame after its
// `toggle`, so it never settles in, and again after any answer.
function sweep(doc: Document): void {
    doc.querySelectorAll<HTMLDialogElement>("dialog[" + MODAL_OPEN + "]").forEach(function (el) {
        if (!matches(el) && (!untold(el) || openAgainstThePage(el))) reconcile(el);
    });
}

function openAgainstThePage(dialog: HTMLDialogElement): boolean {
    return dialog.open && dialog.getAttribute(MODAL_OPEN) !== "true";
}

function scan(root: Element): void {
    if (root.hasAttribute(MODAL_OPEN)) reconcile(root);
    root.querySelectorAll("[" + MODAL_OPEN + "]").forEach(reconcile);
}

// The modal a close request goes to. The engine sends Escape to the topmost modal whatever has focus, and focus
// often rests on nothing inside one: Ui.Modal's placeholder takes it as the dialog opens and is gone 150 ms later
// (ui.css). So: the modal focus is in when it is in one, and otherwise the open modal opened last. Asked only of
// the focused element, an Escape pressed a moment after the dialog opened closed one that says it does not close
// on Escape.
function requested(doc: Document, target: EventTarget | null): HTMLElement | null {
    const inside = near(target, "dialog:modal");
    if (inside) {
        return inside;
    }
    const open = doc.querySelectorAll<HTMLDialogElement>("dialog:modal");
    let top: HTMLDialogElement | null = null;
    for (let i = 0; i < open.length; i++) {
        if (!top || (openedAt.get(open[i]) || 0) >= (openedAt.get(top) || 0)) {
            top = open[i];
        }
    }
    return top;
}

function outside(dialog: Element, e: MouseEvent): boolean {
    const box = dialog.getBoundingClientRect();
    return e.clientX < box.left || e.clientX > box.right || e.clientY < box.top || e.clientY > box.bottom;
}

function installModal(doc: Document): void {
    if (typeof MutationObserver === "function") {
        new MutationObserver(function (records) {
            for (const record of records) {
                if (record.type === "attributes") {
                    reconcile(record.target as Element);
                    continue;
                }
                record.addedNodes.forEach(function (n) {
                    if (n instanceof Element) scan(n);
                });
            }
            arrived(doc);
            sweepSoon();
        }).observe(doc.documentElement, {subtree: true, childList: true, attributes: true, attributeFilter: [MODAL_OPEN]});
        scan(doc.documentElement);
        converges(function () { sweep(doc); });
    }

    // From here on the focus is the reader's to move.
    for (const act of ["pointerdown", "keydown"] as const) {
        listen(act, function () { waiting = null; }, {capture: true, passive: true});
    }

    // data-open follows the dialog, however it was opened or closed. `toggle` on a dialog is recent, so
    // `close` is listened for as well; neither bubbles.
    listen("toggle", function (e) {
        const dialog = e.target;
        if (dialog instanceof HTMLDialogElement) {
            mark(dialog, dialog.open);
        }
    }, true);
    listen("close", function (e) {
        if (e.target instanceof HTMLDialogElement) {
            mark(e.target, false);
        }
    }, true);

    // A press outside. The backdrop is the dialog's own pseudo-element, so the press arrives ON the dialog,
    // outside its box. Both ends of the press have to be outside: dragging a selection out of a field and
    // letting go over the backdrop is not a dismissal.
    //
    // Nor is the second press of a double one (`detail` counts the presses of one sequence). The first press
    // decided: it dismissed the dialog already, or it was what opened it — the cross of an editor that asks
    // about its unsaved form, "Cancel" — and the second lands on the backdrop of the question the first one
    // raised. Taken as a press outside, it answered "stay" before the question had faded in, and the editor
    // the reader closed stayed open with nothing on screen to say why.
    let downOutside: Element | null = null;
    listen("pointerdown", function (e) {
        const dialog = e.target;
        downOutside = dialog instanceof HTMLDialogElement && dialog.hasAttribute(MODAL) && outside(dialog, e) ? dialog : null;
    }, true);
    listen("click", function (e) {
        const dialog = e.target;
        if (!(dialog instanceof HTMLDialogElement) || dialog !== downOutside || !outside(dialog, e)) {
            return;
        }
        downOutside = null;
        if (e.detail > 1) {
            return;
        }
        const by = dialog.getAttribute(MODAL);
        // closedby="any" is the platform doing this already, where it exists.
        if (by === "press" || (by === "any" && !("closedBy" in dialog && (dialog as Dialog).closedBy === "any"))) {
            dismiss(dialog);
        }
    }, true);

    // Escape, on a dialog that says it does not close on it. Preventing the key is what keeps the close
    // request from being made at all — refusing the `cancel` event instead is honoured only once in a row.
    // (closedby="none" beside it also covers a phone's back gesture, where the engine has it.)
    listen("keydown", function (e) {
        if (e.key !== "Escape") {
            return;
        }
        const dialog = requested(doc, e.target);
        const by = dialog ? dialog.getAttribute(MODAL) : null;
        if (by === "press" || by === "none") {
            e.preventDefault();
        }
    }, true);

    // Invoker commands, for an engine without them. One with them never reaches the body of this: it has
    // already run the command, and the test is one property read.
    listen("click", function (e) {
        // Asked of the prototype, not of the button: the DOM typings say every button has the property, so
        // testing the element itself tells the compiler nothing is left to handle below.
        if ("commandForElement" in HTMLButtonElement.prototype || e.defaultPrevented) {
            return;
        }
        const button = near(e.target, "button[commandfor]");
        if (!(button instanceof HTMLButtonElement) || button.disabled) {
            return;
        }
        const target = doc.getElementById(button.getAttribute("commandfor") || "");
        const command = button.getAttribute("command");
        if (target instanceof HTMLDialogElement) {
            if (command === "show-modal") {
                showModal(target);
            } else if (command === "close") {
                close(target);
            } else if (command === "request-close") {
                dismiss(target);
            } else {
                return;
            }
            e.preventDefault(); // the popovertarget beside it was the fallback for exactly this
        } else if (target && target.hasAttribute("popover") && command) {
            const want = command === "show-popover" ? true : command === "hide-popover" ? false
                : command === "toggle-popover" ? !isShown(target) : null;
            if (want !== null && !button.hasAttribute("popovertarget")) {
                setShown(target, want);
            }
        }
    });
}

if (page) {
    installPopoverFocus(page);
    installSwipeKeepsOpen(page);
    installModal(page);
}
